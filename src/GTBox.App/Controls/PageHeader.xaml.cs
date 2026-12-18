using System.Windows;
using System.Windows.Controls;

namespace GTBox.App.Controls;

/// <summary>统一的页面头：标题 + 副标题 + 右侧操作区（v1.79 设计系统）。</summary>
public partial class PageHeader : UserControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(PageHeader),
        new PropertyMetadata("", (d, _) => ((PageHeader)d).Sync()));

    public static readonly DependencyProperty SubtitleProperty = DependencyProperty.Register(
        nameof(Subtitle), typeof(string), typeof(PageHeader),
        new PropertyMetadata("", (d, _) => ((PageHeader)d).Sync()));

    public static readonly DependencyProperty ActionsProperty = DependencyProperty.Register(
        nameof(Actions), typeof(object), typeof(PageHeader),
        new PropertyMetadata(null, (d, e) => ((PageHeader)d).ActionsHost.Content = e.NewValue));

    public PageHeader()
    {
        InitializeComponent();
        Sync();
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Subtitle
    {
        get => (string)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public object? Actions
    {
        get => GetValue(ActionsProperty);
        set => SetValue(ActionsProperty, value);
    }

    private void Sync()
    {
        if (TitleText is null) return;
        TitleText.Text = Title;
        SubtitleText.Text = Subtitle;
        SubtitleText.Visibility = string.IsNullOrWhiteSpace(Subtitle) ? Visibility.Collapsed : Visibility.Visible;
    }
}
