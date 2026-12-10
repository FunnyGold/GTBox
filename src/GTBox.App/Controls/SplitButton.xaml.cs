using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace GTBox.App.Controls;

/// <summary>拆分按钮：主按钮执行默认动作，▾ 弹出菜单放同一件事的其他做法。</summary>
public partial class SplitButton : UserControl
{
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(SplitButton),
        new PropertyMetadata("", (d, e) => ((SplitButton)d).MainButton.Content = e.NewValue));

    public static readonly DependencyProperty CommandProperty = DependencyProperty.Register(
        nameof(Command), typeof(ICommand), typeof(SplitButton),
        new PropertyMetadata(null, (d, e) => ((SplitButton)d).MainButton.Command = (ICommand?)e.NewValue));

    public static readonly DependencyProperty MenuProperty = DependencyProperty.Register(
        nameof(Menu), typeof(object), typeof(SplitButton),
        new PropertyMetadata(null, (d, e) => ((SplitButton)d).MenuHost.Content = e.NewValue));

    public static readonly DependencyProperty MenuWidthProperty = DependencyProperty.Register(
        nameof(MenuWidth), typeof(double), typeof(SplitButton),
        new PropertyMetadata(240.0, (d, e) => ((SplitButton)d).MenuBorder.Width = (double)e.NewValue));

    public static readonly DependencyProperty ButtonToolTipProperty = DependencyProperty.Register(
        nameof(ButtonToolTip), typeof(string), typeof(SplitButton),
        new PropertyMetadata("", (d, e) => ((SplitButton)d).MainButton.ToolTip = e.NewValue));

    public SplitButton()
    {
        InitializeComponent();
        MenuBorder.Width = MenuWidth;
    }

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public ICommand? Command
    {
        get => (ICommand?)GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    public object? Menu
    {
        get => GetValue(MenuProperty);
        set => SetValue(MenuProperty, value);
    }

    public double MenuWidth
    {
        get => (double)GetValue(MenuWidthProperty);
        set => SetValue(MenuWidthProperty, value);
    }

    public string ButtonToolTip
    {
        get => (string)GetValue(ButtonToolTipProperty);
        set => SetValue(ButtonToolTipProperty, value);
    }

    private void OnMenuItemClick(object sender, RoutedEventArgs e) => MenuPopup.IsOpen = false;
}
