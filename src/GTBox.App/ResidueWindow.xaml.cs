using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using GTBox.Core;
using GTBox.App.Controls;
using GTBox.Core.Audit;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

public class ResidueWindow : Window
{
    private readonly GameEntry _game;
    private readonly TranslationProject? _project;
    private readonly ResidueReport _report;
    private readonly ListCollectionView _view;

    public ResidueWindow(GameEntry game, TranslationProject? project, ResidueReport report)
    {
        _game = game;
        _project = project;
        _report = report;
        Title = $"漏翻检查 · {game.DisplayTitle}";
        Height = 640; Width = 860;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xEF, 0xE6, 0xD4));
        Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x17, 0x14, 0x0F));
        FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI");
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/GTBox;component/Themes/Constructivist.xaml") });

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Margin = new Thickness(18);

        var title = new TextBlock
        {
            Text = $"漏翻检查报告 · {game.DisplayTitle}",
            Foreground = (System.Windows.Media.Brush)FindResource("CInk"),
            FontFamily = (System.Windows.Media.FontFamily)FindResource("CDisplayFont"),
            FontSize = 22, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 6)
        };
        root.Children.Add(title);
        Grid.SetRow(title, 0);

        var counts = new TextBlock
        {
            Text = $"项目 {report.ProjectSegments} 段（已译 {report.ProjectTranslated}） · " +
                   $"重新提取 {report.FreshExtracted} 段/{report.FilesScanned} 文件 · " +
                   $"未提取 {report.UnExtractedCount} · 未翻译 {report.UntranslatedCount} · 解析失败 {report.ParseFailedCount}",
            Foreground = (System.Windows.Media.Brush)FindResource("CMuted"),
            FontSize = 12, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap
        };
        root.Children.Add(counts);
        Grid.SetRow(counts, 1);

        var list = new ListBox
        {
            ItemsSource = null,
            Background = (System.Windows.Media.Brush)FindResource("CCard"),
            Foreground = (System.Windows.Media.Brush)FindResource("CInk"),
            BorderBrush = (System.Windows.Media.Brush)FindResource("CInk"),
            BorderThickness = new Thickness(2),
            Padding = new Thickness(6),
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        // 关闭整条横向滚动，启用按可用宽度换行；否则 TextWrapping=Wrap 会被无限宽度测量架空。
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Auto);
        list.ItemTemplate = BuildTemplate();
        _view = new ListCollectionView(report.Items.ToList());
        _view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ResidueItem.Kind)));
        list.ItemsSource = _view;
        if (report.Items.Count == 0)
        {
            var empty = new EmptyState
            {
                Icon = "✅",
                Title = "没有发现漏翻项",
                Body = "项目已覆盖引擎能提取的文本。如果游戏里还有英文，先在翻译中心点「提取文本」再扫一次。",
                Margin = new Thickness(0, 24, 0, 0)
            };
            root.Children.Add(empty);
            Grid.SetRow(empty, 2);
        }
        else
        {
            root.Children.Add(list);
            Grid.SetRow(list, 2);
        }

        var bar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0)
        };
        var addButton = new Button { Content = "把「未提取」加入项目", Style = (Style)FindResource("CButtonInk"), Margin = new Thickness(0, 0, 8, 0) };
        addButton.Click += (_, _) => AddToProject();
        addButton.IsEnabled = report.UnExtractedCount > 0;
        var copyButton = new Button { Content = "复制清单", Style = (Style)FindResource("CButtonPaper"), Foreground = (System.Windows.Media.Brush)FindResource("CInk"), Margin = new Thickness(0, 0, 8, 0) };
        copyButton.Click += (_, _) =>
        {
            try { Clipboard.SetText(report.Summary() + Environment.NewLine + string.Join(Environment.NewLine, report.Items.Take(500).Select(i => $"[{i.Kind}] {i.Text}"))); }
            catch { }
        };
        var closeButton = new Button { Content = "关闭", Style = (Style)FindResource("CButtonSignal"), IsCancel = true };
        closeButton.Click += (_, _) => Close();
        bar.Children.Add(addButton);
        bar.Children.Add(copyButton);
        bar.Children.Add(closeButton);
        root.Children.Add(bar);
        Grid.SetRow(bar, 3);

        Content = root;
    }

    private static DataTemplate BuildTemplate()
    {
        var template = new DataTemplate();
        var sp = new FrameworkElementFactory(typeof(StackPanel));
        sp.SetValue(StackPanel.MarginProperty, new Thickness(2, 3, 2, 3));
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.SetBinding(TextBlock.TextProperty, new Binding(nameof(ResidueItem.Text)) { Converter = new ShortTextConverter() });
        text.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        text.SetValue(TextBlock.FontSizeProperty, 12.0);
        // 动态模板不继承窗口 Foreground；显式墨色，防止旧全局浅色前景落到纸底上。
        text.SetValue(TextBlock.ForegroundProperty, new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x17, 0x14, 0x0F)));
        var meta = new FrameworkElementFactory(typeof(TextBlock));
        meta.SetBinding(TextBlock.TextProperty, new Binding(nameof(ResidueItem.Note)));
        meta.SetValue(TextBlock.FontSizeProperty, 10.5);
        meta.SetValue(TextBlock.ForegroundProperty, new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6E, 0x67, 0x58)));
        meta.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
        sp.AppendChild(text);
        sp.AppendChild(meta);
        template.VisualTree = sp;
        return template;
    }

    private sealed class ShortTextConverter : System.Windows.Data.IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        {
            var s = (value as string ?? "").Replace('\n', ' ');
            return s.Length <= 160 ? s : s[..160] + "…";
        }
        public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => value;
    }

    private void AddToProject()
    {
        if (_project is null) return;
        var existing = new HashSet<string>(_project.Segments.Select(s => ResidueScanner.Norm(s.Original)), StringComparer.Ordinal);
        var added = 0;
        foreach (var item in _report.Items.Where(i => i.Kind == ResidueKind.UnExtracted))
        {
            var key = ResidueScanner.Norm(item.Text);
            if (key.Length == 0 || !existing.Add(key)) continue;
            _project.Segments.Add(new Segment
            {
                Id = $"res-{_project.Segments.Count + 1}",
                File = "",
                Locator = item.Location,
                Original = item.Text,
                Kind = "residue"
            });
            added++;
        }
        if (added == 0) { ThemedDialog.Info(this, "没有需要补充的条目。", Title); return; }
        if (!ProjectStore.Save(_project))
        {
            ThemedDialog.Info(this, "检测到项目文件已被其他程序修改，本次保存未覆盖磁盘上的外部版本。\n请关闭此窗口，回到主界面重新选择游戏后再做残留补充。", "项目文件冲突");
            return;
        }
        ThemedDialog.Info(this, $"已加入 {added} 条到项目，回到「翻译中心」翻译即可。", Title);
    }
}
