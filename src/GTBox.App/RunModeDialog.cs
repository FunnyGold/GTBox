using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>Round109：游戏库「运行方式…」选择弹窗（纸底粗黑边构成主义；默认第一可用、不记忆）。</summary>
public sealed class RunModeDialog : Window
{
    public GameRunMode? SelectedMode { get; private set; }
    private readonly Dictionary<GameRunMode, RadioButton> _radios = new();

    private static Brush B(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    private static Style? Paper() => Application.Current?.TryFindResource("CButtonPaper") as Style;
    private static Style? Signal() => Application.Current?.TryFindResource("CButtonSignal") as Style;

    private Button MakeButton(string text, string aid, bool signal = false)
    {
        var b = new Button { Content = text, Style = signal ? Signal() : Paper(), Height = 36, MinHeight = 36, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(8, 0, 0, 0), MinWidth = 88 };
        if (signal) b.Foreground = Brushes.White;
        AutomationProperties.SetAutomationId(b, aid);
        AutomationProperties.SetName(b, text);
        return b;
    }

    public RunModeDialog(GameEntry game, IReadOnlyList<RunModeChoice> choices)
    {
        Title = "选择运行方式 · " + game.DisplayTitle;
        Width = 760; Height = 640; MinWidth = 620; MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = B("#F5EEE0");
        FontFamily = new FontFamily("Microsoft YaHei UI, Microsoft YaHei");
        AutomationProperties.SetAutomationId(this, "RunModeDialog");
        AutomationProperties.SetName(this, "选择运行方式");

        var outer = new Grid { Margin = new Thickness(16) };
        var card = new Border
        {
            Background = B("#F5EEE0"), BorderBrush = B("#17140F"), BorderThickness = new Thickness(3),
            Padding = new Thickness(22, 18, 22, 16)
        };
        outer.Children.Add(card);
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // header
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // scroll
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // buttons
        card.Child = grid;

        var header = new StackPanel();
        var kicker = new TextBlock { Text = "RUN MODE · 运行方式", Foreground = B("#C8251C"), FontFamily = new FontFamily("Consolas"), FontWeight = FontWeights.Bold, FontSize = 11 };
        var title = new TextBlock { Text = "选择运行方式 · " + game.DisplayTitle, Foreground = B("#17140F"), FontWeight = FontWeights.Bold, FontSize = 22, Margin = new Thickness(0, 5, 0, 0), TextWrapping = TextWrapping.Wrap };
        var intro = new TextBlock { Text = "不修改游戏文件；运行时译文仅在本次运行生效。", Foreground = B("#6E6758"), FontSize = 12, Margin = new Thickness(0, 5, 0, 10), TextWrapping = TextWrapping.Wrap };
        header.Children.Add(kicker); header.Children.Add(title); header.Children.Add(intro);
        grid.Children.Add(header);

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Margin = new Thickness(0, 0, 0, 8) };
        var stack = new StackPanel();
        scroll.Content = stack;
        Grid.SetRow(scroll, 1); grid.Children.Add(scroll);

        string[] ids = { "RunModeEmbedButton", "RunModeLaunchAttachButton", "RunModeLaunchOnlyButton", "RunModeAttachExistingButton" };
        GameRunMode[] modes = { GameRunMode.Embed, GameRunMode.LaunchAttach, GameRunMode.OpenOnly, GameRunMode.AttachExisting };
        foreach (var choice in choices)
        {
            int idx = Array.IndexOf(modes, choice.Mode);
            if (idx < 0) continue;
            if (choice.Mode == GameRunMode.AttachExisting)
            {
                var sep = new Border { Height = 2, Background = B("#17140F"), Margin = new Thickness(0, 10, 0, 8) };
                stack.Children.Add(sep);
                var secondaryLabel = new TextBlock { Text = "次级入口", Foreground = B("#C8251C"), FontFamily = new FontFamily("Consolas"), FontWeight = FontWeights.Bold, FontSize = 10.5, Margin = new Thickness(0, 0, 0, 4) };
                stack.Children.Add(secondaryLabel);
                var attachBtn = MakeButton("附加到已打开的游戏…", "RunModeAttachExistingButton");
                attachBtn.HorizontalAlignment = HorizontalAlignment.Left; attachBtn.Margin = new Thickness(0, 0, 0, 0);
                attachBtn.IsEnabled = choice.Enabled; attachBtn.ToolTip = choice.Enabled ? choice.Description : choice.DisabledReason;
                attachBtn.Click += (_, _) => { SelectedMode = GameRunMode.AttachExisting; DialogResult = true; };
                AutomationProperties.SetHelpText(attachBtn, choice.Description);
                stack.Children.Add(attachBtn);
                stack.Children.Add(new TextBlock { Text = choice.Description, Foreground = B("#6E6758"), FontSize = 11, Margin = new Thickness(0, 4, 0, 2), TextWrapping = TextWrapping.Wrap });
                if (!choice.Enabled) stack.Children.Add(new TextBlock { Text = "禁用原因：" + choice.DisabledReason, Foreground = B("#C8251C"), FontSize = 11, Margin = new Thickness(0, 0, 0, 2), TextWrapping = TextWrapping.Wrap });
                continue;
            }
            var row = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
            var rb = new RadioButton { Content = (idx + 1) + ". " + choice.Title, GroupName = "RunMode", IsEnabled = choice.Enabled, Height = 36, MinHeight = 36, Foreground = B("#17140F"), FontWeight = FontWeights.Bold, FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center };
            rb.IsChecked = false;
            AutomationProperties.SetAutomationId(rb, ids[idx]);
            AutomationProperties.SetName(rb, choice.Title);
            AutomationProperties.SetHelpText(rb, choice.Description);
            AutomationProperties.SetItemStatus(rb, choice.Enabled ? "可用" : "禁用：" + choice.DisabledReason);
            _radios[choice.Mode] = rb;
            row.Children.Add(rb);
            row.Children.Add(new TextBlock { Text = choice.Description, Foreground = B("#6E6758"), FontSize = 11, Margin = new Thickness(28, 0, 0, 0), TextWrapping = TextWrapping.Wrap });
            if (!choice.Enabled)
                row.Children.Add(new TextBlock { Text = "禁用原因：" + choice.DisabledReason, Foreground = B("#C8251C"), FontSize = 11, Margin = new Thickness(28, 3, 0, 0), TextWrapping = TextWrapping.Wrap });
            stack.Children.Add(row);
        }
        var first = RunModeChoices.FirstEnabled(choices);
        if (first is { } fm && _radios.TryGetValue(fm, out var defaultRadio)) defaultRadio.IsChecked = true;

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        var cancel = MakeButton("取消", "RunModeCancelButton");
        cancel.IsCancel = true; cancel.Margin = new Thickness(0, 0, 0, 0);
        cancel.Click += (_, _) => { SelectedMode = null; DialogResult = false; };
        var confirm = MakeButton("以所选方式运行", "RunModeConfirmButton", signal: true);
        confirm.IsEnabled = first is not null;
        confirm.Click += (_, _) =>
        {
            var picked = _radios.FirstOrDefault(kv => kv.Value.IsChecked == true).Key;
            if (_radios.Any(kv => kv.Value.IsChecked == true)) { SelectedMode = picked; DialogResult = true; }
        };
        buttons.Children.Add(cancel); buttons.Children.Add(confirm);
        Grid.SetRow(buttons, 2); grid.Children.Add(buttons);
        Content = outer;
        PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) { SelectedMode = null; DialogResult = false; e.Handled = true; } };
        Loaded += (_, _) => { if (first is { } f && _radios.TryGetValue(f, out var r)) r.Focus(); };
    }
}
