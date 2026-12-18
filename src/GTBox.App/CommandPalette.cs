using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace GTBox.App;

/// <summary>Ctrl+K 命令面板：搜索页面 / 常用动作，回车执行。新构造主义直角样式。</summary>
public class CommandPalette : Window
{
    private readonly ListBox _list;
    private readonly TextBox _search;
    private readonly List<MainViewModel.PaletteItem> _all;
    private readonly MainViewModel _vm;

    private static Brush B(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;

    public CommandPalette(MainViewModel vm)
    {
        Title = "命令面板";
        Width = 640; Height = 450;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Background = B("#17140F");
        FontFamily = new FontFamily("Microsoft YaHei UI");
        _vm = vm;
        _all = vm.BuildPaletteItems();

        var shell = new Border
        {
            Background = B("#EFE6D4"), BorderBrush = B("#17140F"), BorderThickness = new Thickness(3),
            Margin = new Thickness(0)
        };
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 标题条
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 搜索
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // 结果
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // 提示

        var head = new Border { Background = B("#17140F"), Padding = new Thickness(18, 11, 18, 11) };
        var headRow = new StackPanel { Orientation = Orientation.Horizontal };
        headRow.Children.Add(new TextBlock { Text = "COMMAND", Foreground = B("#C8251C"), FontFamily = new FontFamily("Consolas"), FontWeight = FontWeights.Bold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        headRow.Children.Add(new TextBlock { Text = " · 命令面板", Foreground = B("#F5EEE0"), FontWeight = FontWeights.Bold, FontSize = 15, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        headRow.Children.Add(new TextBlock { Text = "Ctrl+K", Foreground = B("#B9AD96"), FontFamily = new FontFamily("Consolas"), FontSize = 10.5, Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        head.Child = headRow;
        root.Children.Add(head);

        _search = new TextBox
        {
            Height = 40, FontSize = 14, Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0),
            Background = B("#F5EEE0"), Foreground = B("#17140F"), CaretBrush = B("#17140F"),
            BorderBrush = B("#17140F"), BorderThickness = new Thickness(2),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(_search, "搜索页面或动作");
        var searchWrap = new Grid { Margin = new Thickness(16, 14, 16, 0), Height = 40 };
        var placeholder = new TextBlock
        {
            Text = "搜索页面或动作…", Foreground = B("#8A8170"), FontSize = 13,
            Margin = new Thickness(13, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false
        };
        _search.TextChanged += (_, _) =>
        {
            placeholder.Visibility = string.IsNullOrEmpty(_search.Text) ? Visibility.Visible : Visibility.Collapsed;
            Refresh();
        };
        _search.KeyDown += OnSearchKey;
        searchWrap.Children.Add(_search);
        searchWrap.Children.Add(placeholder);
        root.Children.Add(searchWrap);
        Grid.SetRow(searchWrap, 1);

        _list = new ListBox
        {
            Margin = new Thickness(16, 10, 16, 0),
            Background = B("#F5EEE0"),
            Foreground = B("#17140F"),
            BorderBrush = B("#17140F"),
            BorderThickness = new Thickness(2),
            FontSize = 13,
            DisplayMemberPath = "Title",
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        var itemStyle = new Style(typeof(ListBoxItem));
        itemStyle.Setters.Add(new Setter(ForegroundProperty, B("#17140F")));
        itemStyle.Setters.Add(new Setter(AutomationProperties.NameProperty, new System.Windows.Data.Binding("Title")));
        itemStyle.Setters.Add(new Setter(PaddingProperty, new Thickness(12, 8, 12, 8)));
        itemStyle.Setters.Add(new Setter(MinHeightProperty, 36.0));
        itemStyle.Setters.Add(new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        itemStyle.Setters.Add(new Setter(FocusVisualStyleProperty, null));
        var itemTemplate = new ControlTemplate(typeof(ListBoxItem));
        var itemBorder = new FrameworkElementFactory(typeof(Border));
        itemBorder.Name = "bd";
        itemBorder.SetValue(BackgroundProperty, B("#F5EEE0"));
        itemBorder.SetValue(BorderBrushProperty, B("#17140F"));
        itemBorder.SetValue(BorderThicknessProperty, new Thickness(0, 0, 0, 1));
        itemBorder.SetValue(PaddingProperty, new Thickness(12, 8, 12, 8));
        var text = new FrameworkElementFactory(typeof(TextBlock));
        text.Name = "tx";
        text.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Title"));
        text.SetValue(TextBlock.FontSizeProperty, 13.0);
        text.SetValue(TextBlock.ForegroundProperty, B("#17140F"));
        text.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
        itemBorder.AppendChild(text);
        itemTemplate.VisualTree = itemBorder;
        itemStyle.Setters.Add(new Setter(TemplateProperty, itemTemplate));
        // selected/hover 通过模板触发器换底色，保持直角、零圆角
        var over = new Trigger { Property = IsMouseOverProperty, Value = true };
        over.Setters.Add(new Setter { Property = Border.BackgroundProperty, Value = B("#E4D8BF"), TargetName = "bd" });
        itemTemplate.Triggers.Add(over);
        var selected = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
        selected.Setters.Add(new Setter { Property = Border.BackgroundProperty, Value = B("#C8251C"), TargetName = "bd" });
        selected.Setters.Add(new Setter { Property = TextBlock.ForegroundProperty, Value = Brushes.White, TargetName = "tx" });
        itemTemplate.Triggers.Add(selected);
        _list.ItemContainerStyle = itemStyle;
        _list.MouseDoubleClick += (_, _) => InvokeSelected();
        root.Children.Add(_list);
        Grid.SetRow(_list, 2);

        var hint = new TextBlock
        {
            Text = "↑↓ 选择 · Enter 执行 · Esc 关闭",
            Foreground = B("#6E6758"), FontSize = 11, Margin = new Thickness(18, 9, 18, 12)
        };
        root.Children.Add(hint);
        Grid.SetRow(hint, 3);

        shell.Child = root;
        Content = shell;
        Loaded += (_, _) => _search.Focus();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        Refresh();
    }

    private void Refresh()
    {
        var shown = CommandPaletteLogic.Filter(_all, _search.Text, i => i.Title, i => i.Hint);
        _list.ItemsSource = shown;
        if (shown.Count > 0) _list.SelectedIndex = 0;
    }

    private void OnSearchKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down) { Move(1); e.Handled = true; }
        else if (e.Key == Key.Up) { Move(-1); e.Handled = true; }
        else if (e.Key == Key.Enter) { InvokeSelected(); e.Handled = true; }
    }

    private void Move(int delta)
    {
        if (_list.Items.Count == 0) return;
        _list.SelectedIndex = CommandPaletteLogic.MoveIndex(_list.SelectedIndex, _list.Items.Count, delta);
        _list.ScrollIntoView(_list.SelectedItem);
    }

    private void InvokeSelected()
    {
        if (_list.SelectedItem is not MainViewModel.PaletteItem item) return;
        Close();
        try { item.Invoke(); } catch (Exception ex) { ThemedDialog.Error(Owner, "执行失败：" + ex.Message); }
    }

    /// <summary>P2-3 CLI 自动化：真实命令面板窗口内设置过滤词并执行首个结果（--palette-test）。</summary>
    internal (bool ok, string detail) RunAutomationCheck()
    {
        var total = _all.Count;
        var initial = _list.Items.Count;
        _search.Text = "设置";
        var filtered = _list.Items.Count;
        var first = (_list.SelectedItem as MainViewModel.PaletteItem)?.Title ?? "";
        InvokeSelected();
        var ok = initial == total && filtered == 1 && first == "跳到 设置" && _vm.PageIndex == 4;
        return (ok, $"total={total} initial={initial} filtered={filtered} first={first} pageIndex={_vm.PageIndex}");
    }
}
