using System.Windows;
using System.Windows.Input;
using System.Runtime.InteropServices;

namespace GTBox.App.Views;

/// <summary>H1-M1：剪贴板取词翻译浮窗（只读原文/可选择复制译文/重试/关闭；Esc 关闭）。</summary>
public partial class ClipboardTranslateWindow : Window
{
    public event Action? RetryRequested;
    private string _lastSource = "";
    public bool IsOcrMode { get; private set; }
    /// <summary>正在加载/识别/翻译中（按钮通常禁用）；若在途请求被新的 F8 取消并最终恢复旧窗，需要把旧加载态改成可重试提示。</summary>
    public bool IsBusy { get; private set; }
    /// <summary>OCR 当前处于截图失败/无文字/识别失败等“重试应重新框选取词”的状态，而不是重译已有原文。</summary>
    public bool OcrRetryNeedsReselect { get; private set; }
    public string SourceText => SourceBox.Text ?? "";

    public ClipboardTranslateWindow()
    {
        InitializeComponent();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
    }

    public void ShowLoading(string source)
    {
        IsOcrMode = false;
        OcrRetryNeedsReselect = false;
        IsBusy = true;
        SourceLabel.Text = "原文（读取自剪贴板，只读）";
        SourceBox.IsReadOnly = true;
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
        IsOcrMode = false;
        OcrRetryNeedsReselect = false;
        IsBusy = false;
        SourceLabel.Text = "原文（读取自剪贴板，只读）";
        SourceBox.IsReadOnly = true;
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
        IsOcrMode = false;
        OcrRetryNeedsReselect = false;
        IsBusy = false;
        SourceLabel.Text = "原文（读取自剪贴板，只读）";
        SourceBox.IsReadOnly = true;
        _lastSource = source;
        SourceBox.Text = source;
        TargetBox.Text = "";
        StatusText.Text = "翻译失败：" + error;
        StatusText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xC8, 0x25, 0x1C));
        CopyButton.IsEnabled = false;
        RetryButton.IsEnabled = true;
    }

    /// <summary>H1-M2：OCR 识别/翻译进行中（保留原文可编辑框，清空译文）。</summary>
    public void ShowOcrLoading(string lang)
    {
        IsOcrMode = true;
        OcrRetryNeedsReselect = false;
        IsBusy = true;
        SourceLabel.Text = "原文（OCR 识别中，可能漏字；识别完成后可直接修改再点“重新翻译”）";
        SourceBox.IsReadOnly = true;
        SourceBox.Text = "";
        TargetBox.Text = "";
        StatusText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6E, 0x67, 0x58));
        StatusText.Text = $"正在识别截图文字（OCR 语言 {lang}）…";
        CopyButton.IsEnabled = false;
        RetryButton.IsEnabled = false;
    }

    /// <summary>H1-M2：修改后的 OCR 原文正在重译（不清空可编辑原文）。</summary>
    public void ShowOcrBusy(string status)
    {
        IsOcrMode = true;
        OcrRetryNeedsReselect = false;
        IsBusy = true;
        SourceBox.IsReadOnly = false;
        TargetBox.Text = "";
        StatusText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6E, 0x67, 0x58));
        StatusText.Text = status;
        CopyButton.IsEnabled = false;
        RetryButton.IsEnabled = false;
    }

    /// <summary>H1-M2：显示 OCR 结果；原文可编辑（修正漏字后点“重新翻译”只重译，不重新截图/OCR）。</summary>
    public void ShowOcrResult(string source, string translated, string status, bool canRetranslate = true)
    {
        IsOcrMode = true;
        OcrRetryNeedsReselect = !canRetranslate;
        IsBusy = false;
        SourceLabel.Text = "原文（OCR 可能有漏字/误读；可直接修改，再点“重新翻译”）";
        SourceBox.IsReadOnly = !canRetranslate;
        _lastSource = source;
        SourceBox.Text = source;
        TargetBox.Text = translated;
        StatusText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6E, 0x67, 0x58));
        StatusText.Text = status;
        CopyButton.IsEnabled = !string.IsNullOrWhiteSpace(translated);
        RetryButton.IsEnabled = true;
    }

    private void OnCopyClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var text = TargetBox.Text ?? "";
            if (text.Length == 0) return;
            // F-33：剪贴板被其它进程短暂占用时最多重试 3 次、间隔 50ms；失败保留原“复制失败：原始异常消息”提示，
            // 不改写译文框/原文框内容。
            ClipboardRetryPolicy.Run(() => Clipboard.SetText(text));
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
