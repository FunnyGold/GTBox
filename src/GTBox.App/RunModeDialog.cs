using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>R119：游戏库「运行」选择弹窗——显式纸底黑边单选模板，启用/禁用/选中/悬停/键盘焦点都保持高对比；默认第一可用、不记忆。</summary>
public sealed class RunModeDialog : Window
{
    public GameRunMode? SelectedMode { get; private set; }
    private readonly Dictionary<GameRunMode, RadioButton> _radios = new();

    private static Brush B(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    // Constructivist.xaml 合并在前端主窗口的 Window.Resources；独立 Window 必须自己加载主题字典，
    // 否则 Application.TryFindResource 找不到 CButtonSignal，确认按钮退回系统灰底 + 白字而看不见（Round112）。
    private Style? Paper() => TryFindResource("CButtonPaper") as Style ?? Application.Current?.TryFindResource("CButtonPaper") as Style;
    private Style? Signal() => TryFindResource("CButtonSignal") as Style ?? Application.Current?.TryFindResource("CButtonSignal") as Style;

    // R119：WPF 默认 RadioButton 模板在本机把未选中/禁用内容绘成近白（#E9EDF5 落在 #FFF9EC 上仅约 1.12:1），
    // 圆点边框也只有约 1.6–4.3:1。这里给出显式构成主义纸底黑边模板：内容 Foreground 真正绑定到模板父级，
    // 所有状态用实色而不是大透明度；禁用态用深棕字 + 虚线感弱化但仍清晰的圆点 + “不可用”徽标。
    private const string RadioTemplateXaml = """
<ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                 xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                 TargetType="{x:Type RadioButton}">
    <Border x:Name="Root" Background="#FFF9EC" BorderBrush="Transparent" BorderThickness="2" CornerRadius="2"
            Padding="2,0,8,0" SnapsToDevicePixels="True" UseLayoutRounding="True"
            TextOptions.TextFormattingMode="Display" TextOptions.TextRenderingMode="ClearType">
        <Grid>
            <Grid.ColumnDefinitions>
                <ColumnDefinition Width="Auto"/>
                <ColumnDefinition Width="*"/>
                <ColumnDefinition Width="Auto"/>
            </Grid.ColumnDefinitions>
            <Grid Width="24" Height="24" VerticalAlignment="Center" HorizontalAlignment="Left">
                <Border x:Name="Ring" Width="22" Height="22" CornerRadius="11" Background="#FFFDF5" BorderBrush="#17140F" BorderThickness="2"
                        HorizontalAlignment="Center" VerticalAlignment="Center" SnapsToDevicePixels="True"/>
                <Border x:Name="Dot" Width="10" Height="10" CornerRadius="5" Background="#C8251C"
                        HorizontalAlignment="Center" VerticalAlignment="Center" Visibility="Collapsed" SnapsToDevicePixels="True"/>
            </Grid>
            <ContentPresenter x:Name="Content" Grid.Column="1" Margin="10,0,0,0" VerticalAlignment="Center" HorizontalAlignment="Left"
                              Content="{TemplateBinding Content}" RecognizesAccessKey="False"
                              TextElement.Foreground="{TemplateBinding Foreground}"
                              TextElement.FontFamily="{TemplateBinding FontFamily}"
                              TextElement.FontSize="{TemplateBinding FontSize}"
                              TextElement.FontWeight="{TemplateBinding FontWeight}">
                <!-- 应用级 Theme.xaml 的隐式 TextBlock 样式把 Foreground 设成深色主题的 #E9EDF5，会盖过继承色；
                     这里用更近的作用域强制绑定到单选控件自身 Foreground（禁用触发器会把它改为深棕 #453E32）。 -->
                <ContentPresenter.Resources>
                    <Style TargetType="TextBlock">
                        <Setter Property="Foreground" Value="{Binding Foreground, RelativeSource={RelativeSource AncestorType={x:Type RadioButton}}}"/>
                        <Setter Property="FontFamily" Value="{Binding FontFamily, RelativeSource={RelativeSource AncestorType={x:Type RadioButton}}}"/>
                        <Setter Property="FontSize" Value="{Binding FontSize, RelativeSource={RelativeSource AncestorType={x:Type RadioButton}}}"/>
                        <Setter Property="FontWeight" Value="{Binding FontWeight, RelativeSource={RelativeSource AncestorType={x:Type RadioButton}}}"/>
                    </Style>
                </ContentPresenter.Resources>
            </ContentPresenter>
            <Border x:Name="DisabledBadge" Grid.Column="2" Visibility="Collapsed" Background="#FFF1E8" BorderBrush="#8F1D15" BorderThickness="1"
                    CornerRadius="2" Padding="6,1,6,1" Margin="10,0,0,0" VerticalAlignment="Center">
                <TextBlock Text="不可用" FontSize="12" FontWeight="Bold" Foreground="#7A1A13" TextOptions.TextFormattingMode="Display"/>
            </Border>
        </Grid>
    </Border>
    <ControlTemplate.Triggers>
        <Trigger Property="IsChecked" Value="True">
            <Setter TargetName="Root" Property="Border.Background" Value="#FFF0C8"/>
            <Setter TargetName="Root" Property="Border.BorderBrush" Value="#17140F"/>
            <Setter TargetName="Dot" Property="UIElement.Visibility" Value="Visible"/>
        </Trigger>
        <Trigger Property="IsKeyboardFocused" Value="True">
            <Setter TargetName="Root" Property="Border.BorderBrush" Value="#C8251C"/>
            <Setter TargetName="Root" Property="Border.Background" Value="#FFF3D6"/>
        </Trigger>
        <Trigger Property="IsMouseOver" Value="True">
            <Setter TargetName="Root" Property="Border.Background" Value="#FFE7AE"/>
        </Trigger>
        <Trigger Property="IsPressed" Value="True">
            <Setter TargetName="Root" Property="Border.Background" Value="#F7D78A"/>
        </Trigger>
        <Trigger Property="IsEnabled" Value="False">
            <Setter Property="Foreground" Value="#453E32"/>
            <Setter TargetName="Root" Property="Border.Background" Value="#F0E8D9"/>
            <Setter TargetName="Root" Property="Border.BorderBrush" Value="Transparent"/>
            <Setter TargetName="Ring" Property="Border.Background" Value="#F8F1E3"/>
            <Setter TargetName="Ring" Property="Border.BorderBrush" Value="#5C5446"/>
            <Setter TargetName="Dot" Property="Border.Background" Value="#5C5446"/>
            <Setter TargetName="DisabledBadge" Property="UIElement.Visibility" Value="Visible"/>
        </Trigger>
    </ControlTemplate.Triggers>
</ControlTemplate>
""";

    private static readonly Lazy<ControlTemplate> RadioTemplate = new(() => (ControlTemplate)XamlReader.Parse(RadioTemplateXaml));

    private static Style CreateRadioStyle()
    {
        var style = new Style(typeof(RadioButton));
        style.Setters.Add(new Setter(Control.TemplateProperty, RadioTemplate.Value));
        style.Setters.Add(new Setter(Control.ForegroundProperty, B("#17140F")));
        style.Setters.Add(new Setter(Control.BackgroundProperty, B("#FFF9EC")));
        style.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
        style.Setters.Add(new Setter(Control.FontFamilyProperty, new FontFamily("Microsoft YaHei")));
        style.Setters.Add(new Setter(Control.FontSizeProperty, 16.0));
        style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold));
        style.Setters.Add(new Setter(FrameworkElement.CursorProperty, System.Windows.Input.Cursors.Hand));
        return style;
    }

    private static TextBlock T(string text, double size, string color, bool bold = false, bool wrap = true, double lineHeight = 0)
    {
        var tb = new TextBlock
        {
            Text = text, FontSize = size, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
            Foreground = B(color), TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap
        };
        if (lineHeight > 0) { tb.LineHeight = lineHeight; tb.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; }
        TextOptions.SetTextFormattingMode(tb, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(tb, TextRenderingMode.ClearType);
        return tb;
    }

    private Button MakeButton(string text, string aid, bool signal = false)
    {
        var b = new Button
        {
            Content = text, Style = signal ? Signal() : Paper(), Height = 40, MinHeight = 40,
            Padding = new Thickness(18, 0, 18, 0), Margin = new Thickness(10, 0, 0, 0), MinWidth = 108,
            FontSize = 14.5, FontWeight = FontWeights.Bold,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            UseLayoutRounding = true, SnapsToDevicePixels = true
        };
        b.Foreground = signal ? Brushes.White : B("#17140F");
        if (b.Style is null)
        {
            // 主题字典加载失败时也不能白字落浅底：显式兜底颜色。
            b.Background = signal ? B("#C8251C") : B("#EFE6D4");
            b.BorderBrush = signal ? B("#C8251C") : B("#17140F");
            b.BorderThickness = new Thickness(2);
        }
        TextOptions.SetTextFormattingMode(b, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(b, TextRenderingMode.ClearType);
        AutomationProperties.SetAutomationId(b, aid);
        AutomationProperties.SetName(b, text);
        return b;
    }

    public RunModeDialog(GameEntry game, IReadOnlyList<RunModeChoice> choices)
    {
        Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/GTBox;component/Themes/Constructivist.xaml", UriKind.Absolute)
        });
        Title = "运行 · " + game.DisplayTitle;
        Width = 840; Height = 730; MinWidth = 700; MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = B("#F5EEE0");
        FontFamily = new FontFamily("Microsoft YaHei");
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.ClearType);
        AutomationProperties.SetAutomationId(this, "RunModeDialog");
        AutomationProperties.SetName(this, "运行");

        var outer = new Grid { Margin = new Thickness(18) };
        var card = new Border
        {
            Background = B("#F5EEE0"), BorderBrush = B("#17140F"), BorderThickness = new Thickness(3),
            Padding = new Thickness(26, 22, 26, 18)
        };
        outer.Children.Add(card);
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        card.Child = grid;

        var header = new StackPanel();
        var kicker = T("RUN · 运行", 12.5, "#C8251C", bold: true, wrap: false);
        kicker.FontFamily = new FontFamily("Consolas");
        var title = T("运行 · " + game.DisplayTitle, 26, "#17140F", bold: true, lineHeight: 36);
        title.Margin = new Thickness(0, 6, 0, 0);
        var intro = T("不修改游戏文件；运行时译文仅在本次运行生效。", 14, "#3A3428", lineHeight: 22);
        intro.Margin = new Thickness(0, 7, 0, 14);
        header.Children.Add(kicker); header.Children.Add(title); header.Children.Add(intro);
        grid.Children.Add(header);

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(0, 0, 0, 10), Padding = new Thickness(0, 0, 6, 0), Focusable = false
        };
        var stack = new StackPanel();
        scroll.Content = stack;
        Grid.SetRow(scroll, 1); grid.Children.Add(scroll);

        string[] ids = { "RunModeEmbedButton", "RunModeLaunchAttachButton", "RunModeLaunchAttachEmbedButton", "RunModeLaunchOnlyButton", "RunModeAttachExistingButton" };
        GameRunMode[] modes = { GameRunMode.Embed, GameRunMode.LaunchAttach, GameRunMode.LaunchAttachEmbed, GameRunMode.OpenOnly, GameRunMode.AttachExisting };
        var radioStyle = CreateRadioStyle();
        foreach (var choice in choices)
        {
            int idx = Array.IndexOf(modes, choice.Mode);
            if (idx < 0) continue;
            if (choice.Mode == GameRunMode.AttachExisting)
            {
                var sep = new Border { Height = 2, Background = B("#17140F"), Margin = new Thickness(0, 10, 0, 10) };
                stack.Children.Add(sep);
                var secondaryLabel = T("次级入口", 12.5, "#C8251C", bold: true, wrap: false);
                secondaryLabel.FontFamily = new FontFamily("Consolas");
                secondaryLabel.Margin = new Thickness(0, 0, 0, 6);
                stack.Children.Add(secondaryLabel);
                var attachBtn = MakeButton("附加到已打开的游戏…", "RunModeAttachExistingButton");
                attachBtn.HorizontalAlignment = HorizontalAlignment.Left; attachBtn.Margin = new Thickness(0, 0, 0, 0);
                attachBtn.IsEnabled = choice.Enabled; attachBtn.ToolTip = choice.Enabled ? choice.Description : choice.DisabledReason;
                attachBtn.Click += (_, _) => { SelectedMode = GameRunMode.AttachExisting; DialogResult = true; };
                AutomationProperties.SetHelpText(attachBtn, choice.Description);
                stack.Children.Add(attachBtn);
                var ad = T(choice.Description, 13.5, "#453E32", lineHeight: 21);
                ad.Margin = new Thickness(0, 7, 0, 0);
                stack.Children.Add(ad);
                if (!choice.Enabled)
                {
                    var ar = T("禁用原因：" + choice.DisabledReason, 13.5, "#A51F16", bold: true, lineHeight: 21);
                    ar.Margin = new Thickness(0, 4, 0, 0);
                    stack.Children.Add(ar);
                }
                continue;
            }
            var rowBorder = new Border
            {
                Background = B("#FFF9EC"), BorderBrush = B("#C9BFA9"), BorderThickness = new Thickness(1),
                Padding = new Thickness(12, 9, 12, 10), Margin = new Thickness(0, 0, 0, 10), UseLayoutRounding = true, SnapsToDevicePixels = true
            };
            var row = new StackPanel();
            var rb = new RadioButton
            {
                Content = (idx + 1) + ". " + choice.Title, GroupName = "RunMode", IsEnabled = choice.Enabled,
                Style = radioStyle, Height = 40, MinHeight = 40, HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Center,
                UseLayoutRounding = true, SnapsToDevicePixels = true
            };
            TextOptions.SetTextFormattingMode(rb, TextFormattingMode.Display);
            TextOptions.SetTextRenderingMode(rb, TextRenderingMode.ClearType);
            rb.IsChecked = false;
            AutomationProperties.SetAutomationId(rb, ids[idx]);
            AutomationProperties.SetName(rb, choice.Title);
            AutomationProperties.SetHelpText(rb, choice.Description);
            AutomationProperties.SetItemStatus(rb, choice.Enabled ? "可用" : "禁用：" + choice.DisabledReason);
            _radios[choice.Mode] = rb;
            row.Children.Add(rb);
            var desc = T(choice.Description, 13.5, "#453E32", lineHeight: 21);
            desc.Margin = new Thickness(36, 3, 0, 0);
            row.Children.Add(desc);
            if (!choice.Enabled)
            {
                var reason = T("禁用原因：" + choice.DisabledReason, 13.5, "#A51F16", bold: true, lineHeight: 21);
                reason.Margin = new Thickness(36, 5, 0, 0);
                row.Children.Add(reason);
            }
            rowBorder.Child = row;
            stack.Children.Add(rowBorder);
        }
        var first = RunModeChoices.FirstEnabled(choices);
        if (first is { } fm && _radios.TryGetValue(fm, out var defaultRadio)) defaultRadio.IsChecked = true;

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = MakeButton("取消", "RunModeCancelButton");
        cancel.IsCancel = true; cancel.Margin = new Thickness(0, 0, 0, 0);
        cancel.Click += (_, _) => { SelectedMode = null; DialogResult = false; };
        var confirm = MakeButton("以所选方式运行", "RunModeConfirmButton", signal: true);
        confirm.IsEnabled = first is not null;
        if (first is null)
        {
            // 全禁用时不再用灰字落红底（叠加主题的禁用透明度后会接近不可读）；改为纸底深字，仍明确是不可用按钮。
            confirm.Foreground = B("#17140F");
            confirm.Background = B("#EFE6D4");
            confirm.BorderBrush = B("#17140F");
        }
        confirm.Click += (_, _) =>
        {
            if (_radios.Any(kv => kv.Value.IsChecked == true))
            {
                SelectedMode = _radios.First(kv => kv.Value.IsChecked == true).Key;
                DialogResult = true;
            }
        };
        buttons.Children.Add(cancel); buttons.Children.Add(confirm);
        Grid.SetRow(buttons, 2); grid.Children.Add(buttons);
        Content = outer;
        PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) { SelectedMode = null; DialogResult = false; e.Handled = true; } };
        Loaded += (_, _) => { if (first is { } f && _radios.TryGetValue(f, out var r)) r.Focus(); };
    }
}
