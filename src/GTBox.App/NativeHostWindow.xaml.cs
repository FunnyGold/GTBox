using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Runtime;

namespace GTBox.App;

/// <summary>
/// 原生引擎（Ren'Py / KiriKiri / RGSS / Tyrano…）的三栏宿主：
/// 左=信息/日志，中=SetParent 嵌进来的游戏窗口，右=工具栏（应用译文/还原/重新嵌入/脱离/截图/结束）。
/// 翻译仍用"启动前写回"，嵌入只是让游戏在 GTBox 里跑。
/// </summary>
public partial class NativeHostWindow : Window
{
    private readonly GameEntry _game;
    private readonly Func<Task<(bool ok, string message)>>? _apply;
    private readonly Func<Task<(bool ok, string message)>>? _restore;
    private readonly bool _autoTest;
    private readonly string? _autoShot;
    private NativeEmbedSession? _session;
    private bool _actionBusy;
    private readonly System.Windows.Threading.DispatcherTimer FitTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private HostChild? _host;

    public NativeHostWindow(GameEntry game, Func<Task<(bool ok, string message)>>? apply,
        Func<Task<(bool ok, string message)>>? restore, bool autoTest = false)
    {
        InitializeComponent();
        _game = game;
        _apply = apply;
        _restore = restore;
        _autoTest = autoTest;
        var ticks = 0;
        FitTimer.Tick += (_, _) =>
        {
            ticks++;
            if (_session is { IsEmbedded: true })
            {
                ResizeSessionToHost();
                _session.ReapplyChrome();
            }
            if (ticks >= 8) FitTimer.Stop();
        };
        Topmost = autoTest;
        _autoShot = Environment.GetEnvironmentVariable("GTBOX_HOSTTEST_SHOT");
        TitleText.Text = game.DisplayTitle;
        ModeText.Text = "原生窗口嵌入（翻译走启动前写回）";
        InfoText.Text = $"引擎：{game.EngineName}\n目录：{game.RootDir}\n{game.ExePath}";
        _host = new HostChild();
        HostArea.Children.Add(_host);
        Loaded += async (_, _) => await StartAsync();
        // 有些引擎启动后会自己改窗口尺寸/样式：前几秒持续顶到宿主大小
        FitTimer.Start();
    }

    private void Log(string msg)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {msg}\n";
        LogText.Text += line;
        if (LogText.Text.Length > 20000) LogText.Text = LogText.Text[^20000..];
    }

    private async Task StartAsync()
    {
        try
        {
            Log("启动游戏并等待主窗口…");
            _session = await NativeEmbedSession.StartAsync(_game, TimeSpan.FromSeconds(90));
            Log("游戏主窗口 HWND=0x" + _session.GameHwnd.ToString("X"));
            await TryEmbedAsync();
            if (_session.IsEmbedded)
            {
                ResizeSessionToHost();
            }
            Log("父窗口=0x" + GetParentOf(_session.GameHwnd).ToString("X") +
                "（宿主子窗口=0x" + _host!.Hwnd.ToString("X") + "）");

            if (_autoTest)
            {
                await Task.Delay(9000);
                if (!string.IsNullOrWhiteSpace(_autoShot) && File.Exists(_autoShot + ".pending") == false)
                {
                    try { ScreenCapture.SaveWindow(new WindowInteropHelper(this).Handle, _autoShot); }
                    catch (Exception ex) { Log("自测截图失败：" + ex.Message); }
                }
                var log = "OK\n嵌入=" + _session.IsEmbedded + "\ngameHwnd=0x" + _session.GameHwnd.ToString("X") +
                          "\nhostHwnd=0x" + _host.Hwnd.ToString("X") + "\n" + LogText.Text;
                if (!string.IsNullOrWhiteSpace(_autoShot))
                {
                    try { File.WriteAllText(_autoShot + ".log", log); } catch { }
                }
                Close();
                Application.Current?.Shutdown();
            }
        }
        catch (Exception ex)
        {
            Log("启动失败：" + ex.Message);
            if (_autoTest)
            {
                try { if (!string.IsNullOrWhiteSpace(_autoShot)) File.WriteAllText(_autoShot + ".log", "FAIL " + ex); } catch { }
                Close();
                Application.Current?.Shutdown();
            }
        }
    }

    /// <summary>SetParent 可能卡在目标窗口的窗口管理器调用上，所以放到后台线程并加超时。</summary>
    private async Task<bool> TryEmbedAsync()
    {
        if (_session is null || _host is null) return false;
        var task = Task.Run(() => _session.Embed(_host!.Hwnd));
        var done = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(8)));
        if (done != task)
        {
            Log("嵌入超时（游戏窗口可能还没响应），先按外部窗口运行；可稍后再点「重新嵌入」");
            ModeText.Text = "未嵌入（超时）";
            return false;
        }
        var (ok, msg) = await task;
        Log(msg);
        ModeText.Text = ok
            ? "已嵌入（父窗口 0x" + _host.Hwnd.ToString("X") + "）"
            : "未能嵌入：" + msg;
        if (ok) ResizeSessionToHost();
        return ok;
    }

    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr hWnd);
    private static IntPtr GetParentOf(IntPtr h) => GetParent(h);

    /// <summary>按 DPI 换算：WPF 的 ActualWidth 是 DIP，子窗口 MoveWindow 要物理像素。</summary>
    private void ResizeSessionToHost()
    {
        if (_session is not { IsEmbedded: true }) return;
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
        _session.Resize((int)(HostArea.ActualWidth * dpi.DpiScaleX),
                        (int)(HostArea.ActualHeight * dpi.DpiScaleY));
    }

    private void OnWindowSizeChanged(object sender, SizeChangedEventArgs e) => ResizeSessionToHost();

    private async void OnApplyClick(object sender, RoutedEventArgs e)
    {
        if (_actionBusy) return;
        if (_apply is null) { Log("当前没有可用的回写入口"); return; }
        if (_session is not null && !ThemedDialog.Confirm(this,
                "游戏正在运行，文件可能被占用，回写可能只写进一部分。\n\n建议先「结束游戏」再回写。仍要继续吗？", "应用译文"))
            return;

        _actionBusy = true;
        SetActionButtons(false);
        try
        {
            Log("开始应用译文（写前自动备份）…");
            var (ok, msg) = await _apply();
            Log(msg);
            if (ok) ThemedDialog.Info(this, msg, "应用译文");
            else ThemedDialog.Error(this, msg, "应用译文");
        }
        catch (Exception ex)
        {
            Log("应用失败：" + ex.Message);
            ThemedDialog.Error(this, "应用失败：" + ex.Message, "应用译文");
        }
        finally { _actionBusy = false; SetActionButtons(true); }
    }

    private async void OnRestoreClick(object sender, RoutedEventArgs e)
    {
        if (_actionBusy) return;
        if (_restore is null) { Log("没有备份入口"); return; }

        _actionBusy = true;
        SetActionButtons(false);
        try
        {
            var (ok, msg) = await _restore();
            Log(msg);
            if (ok) ThemedDialog.Info(this, msg, "还原最近备份");
            else ThemedDialog.Error(this, "还原没有完全成功：\n" + msg, "还原最近备份");
        }
        catch (Exception ex)
        {
            Log("还原失败：" + ex.Message);
            ThemedDialog.Error(this, "还原失败：" + ex.Message, "还原最近备份");
        }
        finally { _actionBusy = false; SetActionButtons(true); }
    }

    private void SetActionButtons(bool enabled)
    {
        ApplyButton.IsEnabled = enabled;
        RestoreButton.IsEnabled = enabled;
    }

    private async void OnReEmbedClick(object sender, RoutedEventArgs e)
    {
        if (_session is null) return;
        ResizeSessionToHost();
        await TryEmbedAsync();
    }

    private void OnDetachClick(object sender, RoutedEventArgs e)
    {
        _session?.Detach();
        ModeText.Text = "已脱离（游戏变成独立窗口）";
        Log("已解除父子关系，游戏在独立窗口继续运行");
    }

    private void OnScreenshot(object sender, RoutedEventArgs e)
    {
        try
        {
            var dir = Path.Combine(AppPaths.DataDir, "screenshots");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"{_game.Id}-native-{DateTime.Now:yyyyMMdd-HHmmss}.png");
            var host = _host?.Hwnd ?? IntPtr.Zero;
            if (host == IntPtr.Zero || _session is not { IsEmbedded: true })
                ScreenCapture.SaveWindow(new WindowInteropHelper(this).Handle, file);
            else
                ScreenCapture.SaveWindow(new WindowInteropHelper(this).Handle, file);
            Log("截图已保存：" + file);
            ThemedDialog.Info(this, "已保存：\n" + file, "截图");
        }
        catch (Exception ex) { Log("截图失败：" + ex.Message); }
    }

    private void OnStopGame(object sender, RoutedEventArgs e)
    {
        if (_session is null) return;
        if (!ThemedDialog.Confirm(this, "结束游戏进程？", "确认")) return;
        _session.Stop(true);
        _session = null;
        Log("已结束游戏");
        Close();
    }

    private void OnCollapseLeft(object sender, RoutedEventArgs e)
    {
        var hide = LeftColumn.Width.Value > 0;
        LeftColumn.Width = hide ? new GridLength(0) : new GridLength(250);
        LeftPanel.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
        CollapseLeftButton.Content = hide ? "展开左侧" : "收起左侧";
    }

    private void OnCollapseRight(object sender, RoutedEventArgs e)
    {
        var hide = RightColumn.Width.Value > 0;
        RightColumn.Width = hide ? new GridLength(0) : new GridLength(210);
        RightPanel.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        var s = _session;
        _session = null;
        if (s is null) return;
        // 同步等清理做完再让窗口销毁：async void 的话窗口会先没，清理在后台跑，
        // 停不掉游戏进程时用户已经看不到任何提示
        try { Task.Run(() => s.Stop(false)).Wait(TimeSpan.FromSeconds(5)); } catch { }
    }

    /// <summary>HwndHost：一个普通子窗口，作为 SetParent 的目标。</summary>
    private sealed class HostChild : System.Windows.Interop.HwndHost
    {
        private IntPtr _hwnd;
        public IntPtr Hwnd => _hwnd;

        protected override HandleRef BuildWindowCore(HandleRef hwndParent)
        {
            _hwnd = CreateWindowEx(0, "static", "", WS_CHILD | WS_VISIBLE | WS_CLIPCHILDREN | WS_CLIPSIBLINGS,
                0, 0, 100, 100, hwndParent.Handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            return new HandleRef(this, _hwnd);
        }

        protected override void DestroyWindowCore(HandleRef hwnd) => DestroyWindow(hwnd.Handle);

        private const uint WS_CHILD = 0x40000000, WS_VISIBLE = 0x10000000,
            WS_CLIPCHILDREN = 0x02000000, WS_CLIPSIBLINGS = 0x04000000;

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateWindowEx(uint exStyle, string className, string windowName, uint style,
            int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hwnd);
    }
}
