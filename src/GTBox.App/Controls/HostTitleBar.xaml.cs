using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace GTBox.App.Controls;

/// <summary>
/// 独立宿主共用窄标题条（28 DIP，不透明）。拖动、双击最大化/还原和系统贴靠由
/// WindowChrome 的原生命中区接管；按钮显式标记 IsHitTestVisibleInChrome。
/// </summary>
public partial class HostTitleBar : UserControl
{
    private const string MaximizeGlyph = "M 1 1 L 11 1 L 11 11 L 1 11 Z";
    private const string RestoreGlyph = "M 3 1 L 11 1 L 11 9 M 1 3 L 9 3 L 9 11 L 1 11 Z";

    private Window? _window;

    public static readonly DependencyProperty HeadingProperty = DependencyProperty.Register(
        nameof(Heading), typeof(string), typeof(HostTitleBar), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty SubheadingProperty = DependencyProperty.Register(
        nameof(Subheading), typeof(string), typeof(HostTitleBar), new PropertyMetadata(string.Empty));

    public string Heading
    {
        get => (string)GetValue(HeadingProperty);
        set => SetValue(HeadingProperty, value);
    }

    public string Subheading
    {
        get => (string)GetValue(SubheadingProperty);
        set => SetValue(SubheadingProperty, value);
    }

    public HostTitleBar()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var window = Window.GetWindow(this);
        if (!ReferenceEquals(window, _window))
        {
            DetachWindow();
            _window = window;
            if (_window is not null)
                _window.StateChanged += OnWindowStateChanged;
        }
        UpdateMaximizeState();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => DetachWindow();

    private void OnWindowStateChanged(object? sender, EventArgs e) => UpdateMaximizeState();

    private void DetachWindow()
    {
        if (_window is not null)
            _window.StateChanged -= OnWindowStateChanged;
        _window = null;
    }

    private Window? HostWindow => _window ?? Window.GetWindow(this);

    private void UpdateMaximizeState()
    {
        if (MaxGlyph is null || MaxButton is null) return;
        var maximized = HostWindow?.WindowState == WindowState.Maximized;
        MaxGlyph.Data = Geometry.Parse(maximized ? RestoreGlyph : MaximizeGlyph);
        var label = maximized ? "还原" : "最大化";
        MaxButton.ToolTip = label;
        AutomationProperties.SetName(MaxButton, label);
    }

    private void OnMinimizeClick(object sender, RoutedEventArgs e)
    {
        if (HostWindow is { } window)
            window.WindowState = WindowState.Minimized;
        e.Handled = true;
    }

    private void OnMaximizeRestoreClick(object sender, RoutedEventArgs e)
    {
        if (HostWindow is { } window)
            window.WindowState = window.WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        e.Handled = true;
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        HostWindow?.Close();
        e.Handled = true;
    }
}
