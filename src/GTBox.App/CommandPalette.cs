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

    public CommandPalette(MainViewModel vm)
    {
        Title = "命令面板";
        Width = 620; Height = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        WindowStyle = WindowStyle.ToolWindow;
        Background = (Brush)FindResource("Bg");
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
        var q = _search.Text.Trim();
        var shown = string.IsNullOrEmpty(q)
            ? _all
            : _all.Where(i => i.Title.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                              i.Hint.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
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
        _list.SelectedIndex = Math.Clamp(_list.SelectedIndex + delta, 0, _list.Items.Count - 1);
        _list.ScrollIntoView(_list.SelectedItem);
    }

    private void InvokeSelected()
    {
        if (_list.SelectedItem is not MainViewModel.PaletteItem item) return;
        Close();
        try { item.Invoke(); } catch (Exception ex) { ThemedDialog.Error(Owner, "执行失败：" + ex.Message); }
    }
}
