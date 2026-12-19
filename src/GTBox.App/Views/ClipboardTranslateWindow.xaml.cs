using System.Windows;
using System.Windows.Input;

namespace GTBox.App.Views;

/// <summary>H1-M1：剪贴板取词翻译浮窗（只读原文/可选择复制译文/重试/关闭；Esc 关闭）。</summary>
public partial class ClipboardTranslateWindow : Window
{
    public event Action? RetryRequested;
    private string _lastSource = "";

    public ClipboardTranslateWindow()
    {
        InitializeComponent();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
    }

    public void ShowLoading(string source)
    {
        _lastSource = source;
        SourceBox.Text = source;
        TargetBox.Text = "";
        StatusText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6E, 0x67, 0x58));
        StatusText.Text = "正在翻译剪贴板文本…（复用当前引擎/术语/缓存/预算）";
        CopyButton.IsEnabled = false;
        RetryButton.IsEnabled = false;
    }

    public void ShowResult(string source, string translated, string status)
    {
        _lastSource = source;
        SourceBox.Text = source;
        TargetBox.Text = translated;
        StatusText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6E, 0x67, 0x58));
        StatusText.Text = status;
        CopyButton.IsEnabled = !string.IsNullOrWhiteSpace(translated);
        RetryButton.IsEnabled = true;
    }

    public void ShowError(string source, string error)
    {
        _lastSource = source;
        SourceBox.Text = source;
        TargetBox.Text = "";
        StatusText.Text = "翻译失败：" + error;
        StatusText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xC8, 0x25, 0x1C));
        CopyButton.IsEnabled = false;
        RetryButton.IsEnabled = true;
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var text = TargetBox.Text ?? "";
            if (text.Length == 0) return;
            Clipboard.SetText(text);
            StatusText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6E, 0x67, 0x58));
            StatusText.Text = "已复制译文到剪贴板。";
        }
        catch (Exception ex)
        {
            StatusText.Text = "复制失败：" + ex.Message;
        }
    }

    private void OnRetryClick(object sender, RoutedEventArgs e) => RetryRequested?.Invoke();
    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            try { DragMove(); } catch { }
        }
    }
}
