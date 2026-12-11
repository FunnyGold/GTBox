using System.Windows;
using GTBox.Core.Models;

namespace GTBox.App;

public partial class PatchPreviewWindow : Window
{
    public PatchPreviewWindow(string scope, PatchResult preview, IReadOnlyList<string> skipped)
    {
        InitializeComponent();
        Heading.Text = scope + " · 写回预览";
        Summary.Text = $"预计修改 {preview.ChangedPaths.Count} 个文件、{preview.ValuesChanged} 处文本。确认后将创建本次还原备份。";
        Files.ItemsSource = preview.ChangedPaths.Order(StringComparer.OrdinalIgnoreCase).ToList();
        Notes.ItemsSource = preview.Warnings.Concat(skipped).DefaultIfEmpty("没有跳过的条目").ToList();
        ApplyButton.IsEnabled = preview.ChangedPaths.Count > 0;
    }

    private void OnApply(object sender, RoutedEventArgs e) => DialogResult = true;
}
