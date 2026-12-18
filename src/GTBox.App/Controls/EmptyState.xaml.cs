using System.Windows;
using System.Windows.Controls;

namespace GTBox.App.Controls;

/// <summary>统一空状态：图标 + 标题 + 说明 + 操作按钮（v1.79 设计系统）。</summary>
public partial class EmptyState : UserControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(EmptyState),
        new PropertyMetadata("", (d, _) => ((EmptyState)d).Sync()));

    public static readonly DependencyProperty BodyProperty = DependencyProperty.Register(
        nameof(Body), typeof(string), typeof(EmptyState),
        new PropertyMetadata("", (d, _) => ((EmptyState)d).Sync()));

    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
        nameof(Icon), typeof(string), typeof(EmptyState),
        new PropertyMetadata("🗂", (d, _) => ((EmptyState)d).Sync()));

    public static readonly DependencyProperty ActionsProperty = DependencyProperty.Register(
        nameof(Actions), typeof(object), typeof(EmptyState),
        new PropertyMetadata(null, (d, e) => ((EmptyState)d).ActionsHost.Content = e.NewValue));

    public EmptyState()
    {
        InitializeComponent();
        Sync();
    }

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Body { get => (string)GetValue(BodyProperty); set => SetValue(BodyProperty, value); }
    public string Icon { get => (string)GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public object? Actions { get => GetValue(ActionsProperty); set => SetValue(ActionsProperty, value); }

    private void Sync()
    {
        if (TitleText is null) return;
        IconText.Text = Icon;
        TitleText.Text = Title;
        BodyText.Text = Body;
        BodyText.Visibility = string.IsNullOrWhiteSpace(Body) ? Visibility.Collapsed : Visibility.Visible;
    }
}
