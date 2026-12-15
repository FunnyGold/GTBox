using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace GTBox.App;

/// <summary>Ctrl+K 命令面板：搜索页面 / 常用动作，回车执行。</summary>
public class CommandPalette : Window
{
    private readonly ListBox _list;
    private readonly TextBox _search;
    private readonly List<MainViewModel.PaletteItem> _all;
    private readonly MainViewModel _vm;

    public CommandPalette(MainViewModel vm)
    {
        Title = "命令面板";
        Width = 620; Height = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.ToolWindow;
        Background = (Brush)FindResource("Bg");
        _vm = vm;
        _all = vm.BuildPaletteItems();

        var root = new Grid { Margin = new Thickness(14) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        _search = new TextBox
        {
            Height = 36, FontSize = 14, Padding = new Thickness(10, 6, 10, 6),
            Background = (Brush)FindResource("Card"),
            Foreground = (Brush)FindResource("Text"),
            BorderBrush = (Brush)FindResource("Border"),
            CaretBrush = (Brush)FindResource("Text")
        };
        _search.TextChanged += (_, _) => Refresh();
        _search.KeyDown += OnSearchKey;
        root.Children.Add(_search);

        _list = new ListBox
        {
            Margin = new Thickness(0, 10, 0, 0),
            Background = (Brush)FindResource("Card"),
            Foreground = (Brush)FindResource("Text"),
            BorderBrush = (Brush)FindResource("Border"),
            FontSize = 13,
            DisplayMemberPath = "Title"
        };
        _list.MouseDoubleClick += (_, _) => InvokeSelected();
        root.Children.Add(_list);
        Grid.SetRow(_list, 1);

        var hint = new TextBlock
        {
            Text = "↑↓ 选择 · Enter 执行 · Esc 关闭",
            Foreground = (Brush)FindResource("Muted"),
            FontSize = 11, Margin = new Thickness(2, 8, 0, 0)
        };
        root.Children.Add(hint);
        Grid.SetRow(hint, 2);

        Content = root;
        Loaded += (_, _) => _search.Focus();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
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
