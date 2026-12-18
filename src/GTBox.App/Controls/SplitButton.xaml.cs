using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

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

    /// <summary>主按钮点击也开关菜单（「更多 ▾」这种没有默认动作的按钮用）。</summary>
    public static readonly DependencyProperty OpenMenuOnClickProperty = DependencyProperty.Register(
        nameof(OpenMenuOnClick), typeof(bool), typeof(SplitButton), new PropertyMetadata(false));

    /// <summary>次要样式（透明底 + 描边），让「更多 ▾」这类入口不抢主按钮的焦点。</summary>
    public static readonly DependencyProperty GhostProperty = DependencyProperty.Register(
        nameof(Ghost), typeof(bool), typeof(SplitButton),
        new PropertyMetadata(false, (d, e) => ((SplitButton)d).ApplyVariant()));

    private Window? _hostWindow;

    public SplitButton()
    {
        InitializeComponent();
        MenuBorder.Width = MenuWidth;
        ApplyVariant();
        MenuPopup.Opened += (_, _) => CaretButton.Opacity = 0.8;
        MenuPopup.Closed += (_, _) => CaretButton.Opacity = 1;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void ApplyVariant()
    {
        var mainKey = Ghost ? "SplitGhostMainButton" : "SplitMainButton";
        var caretKey = Ghost ? "SplitGhostCaretButton" : "SplitCaretButton";
        if (FindResource(mainKey) is Style main) MainButton.Style = main;
        if (FindResource(caretKey) is Style caret) CaretButton.Style = caret;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _hostWindow = Window.GetWindow(this);
        if (_hostWindow is not null) _hostWindow.PreviewMouseDown += OnHostPreviewMouseDown;
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_hostWindow is not null) _hostWindow.PreviewMouseDown -= OnHostPreviewMouseDown;
        _hostWindow = null;
    }

    /// <summary>Popup 是 StaysOpen=True（否则点 ▾ 关菜单时，MouseDown 先被 Popup 关掉、Click 又把它打开），
    /// 所以外部点击要自己收：点在按钮区之外一律关菜单。</summary>
    private void OnHostPreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!MenuPopup.IsOpen) return;
        if (e.OriginalSource is DependencyObject src && IsInside(src, this)) return;
        MenuPopup.IsOpen = false;
    }

    private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (!MenuPopup.IsOpen) return;
        if (e.OriginalSource is not DependencyObject src || !IsInside(src, this)) return;

        MenuPopup.IsOpen = false;
        // ▾ 的这次点击只用来关菜单，不能再把菜单打开
        if (OpenMenuOnClick || IsInside(src, CaretButton)) e.Handled = true;
    }

    private static bool IsInside(DependencyObject node, DependencyObject ancestor)
    {
        for (var cur = node; cur is not null; cur = VisualTreeHelper.GetParent(cur))
            if (ReferenceEquals(cur, ancestor)) return true;
        return false;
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

    public bool OpenMenuOnClick
    {
        get => (bool)GetValue(OpenMenuOnClickProperty);
        set => SetValue(OpenMenuOnClickProperty, value);
    }

    public bool Ghost
    {
        get => (bool)GetValue(GhostProperty);
        set => SetValue(GhostProperty, value);
    }

    private void OnMainButtonClick(object sender, RoutedEventArgs e)
    {
        if (!OpenMenuOnClick) return;
        MenuPopup.IsOpen = true;
    }

    private void OnCaretClick(object sender, RoutedEventArgs e)
    {
        if (MenuPopup.IsOpen) return;
        MenuPopup.IsOpen = true;
    }

    private void OnMenuItemClick(object sender, RoutedEventArgs e) => MenuPopup.IsOpen = false;
}
