using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using GTBox.Core.Models;

namespace GTBox.App.Views;

/// <summary>新前端 Shell（从零按 DrawAI 02 画板搭建；不复用旧 MainWindow.xaml 视觉树）。</summary>
public partial class ConstructivistShellWindow : Window, IUiService
{
    private readonly MainViewModel _vm;

    public sealed class ShellNavItem
    {
        public string Number { get; init; } = "";
        public string Title { get; init; } = "";
        public int PageIndex { get; init; }
    }

    public List<ShellNavItem> DesignNavItems { get; } = new()
    {
        new() { Number = "01", Title = "游戏库", PageIndex = 0 },
        new() { Number = "02", Title = "翻译中心", PageIndex = 1 },
        new() { Number = "03", Title = "术语表", PageIndex = 2 },
        new() { Number = "04", Title = "工具箱", PageIndex = 3 },
        new() { Number = "05", Title = "设置", PageIndex = 4 },
    };

    public ConstructivistShellWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel(this);
        DataContext = _vm;
    }

    private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        try { if (e.ClickCount == 2) OnMaxRestore(sender, e); else DragMove(); } catch { }
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaxRestore(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnCardRunClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: GameEntry g })
        {
            _vm.SelectedGame = g;
            if (_vm.RunInHostCommand.CanExecute(null)) _vm.RunInHostCommand.Execute(null);
        }
    }

    // ── IUiService（新 Shell 自己的实现；不依赖旧 MainWindow） ──
    public string? PickFile(string filter, string title)
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = filter, Title = title };
        return d.ShowDialog(this) == true ? d.FileName : null;
    }

    public string? PickFolder(string title)
    {
        var d = new Microsoft.Win32.OpenFolderDialog { Title = title };
        return d.ShowDialog(this) == true ? d.FolderName : null;
    }

    public string? SaveFile(string filter, string defaultName, string title)
    {
        var d = new Microsoft.Win32.SaveFileDialog { Filter = filter, FileName = defaultName, Title = title };
        return d.ShowDialog(this) == true ? d.FileName : null;
    }

    public bool Confirm(string message, string title = "确认") => ThemedDialog.Confirm(this, message, title);
    public void Info(string message) => ThemedDialog.Info(this, message);
    public void Error(string message) => ThemedDialog.Error(this, message);
    public void OpenFolder(string path) { try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { } }
    public void OpenUrl(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }
}
