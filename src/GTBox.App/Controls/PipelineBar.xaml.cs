using System.Collections;
using System.Windows;
using System.Windows.Controls;

namespace GTBox.App.Controls;

/// <summary>流程条：四步状态 + 主按钮 + 更多（v1.81 改版）。</summary>
public partial class PipelineBar : UserControl
{
    public static readonly DependencyProperty StepsProperty = DependencyProperty.Register(
        nameof(Steps), typeof(IEnumerable), typeof(PipelineBar), new PropertyMetadata(null));

    public static readonly DependencyProperty PrimaryProperty = DependencyProperty.Register(
        nameof(Primary), typeof(object), typeof(PipelineBar),
        new PropertyMetadata(null, (d, e) => ((PipelineBar)d).PrimaryHost.Content = e.NewValue));

    public static readonly DependencyProperty SecondaryProperty = DependencyProperty.Register(
        nameof(Secondary), typeof(object), typeof(PipelineBar),
        new PropertyMetadata(null, (d, e) => ((PipelineBar)d).SecondaryHost.Content = e.NewValue));

    public PipelineBar()
    {
        InitializeComponent();
    }

    public IEnumerable? Steps
    {
        get => (IEnumerable?)GetValue(StepsProperty);
        set => SetValue(StepsProperty, value);
    }

    public object? Primary
    {
        get => GetValue(PrimaryProperty);
        set => SetValue(PrimaryProperty, value);
    }

    public object? Secondary
    {
        get => GetValue(SecondaryProperty);
        set => SetValue(SecondaryProperty, value);
    }
}
