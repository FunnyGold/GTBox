using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GTBox.App;

/// <summary>把窗口的可视化树导出为文本，用于在没有截图工具时验证界面是否真的画出来了。</summary>
public static class UiDump
{
    public static string Dump(DependencyObject root)
    {
        var sb = new StringBuilder();
        int count = 0, visible = 0, zero = 0;
        Walk(root, 0, true, sb, ref count, ref visible, ref zero);
        sb.AppendLine(new string('-', 60));
        sb.AppendLine($"元素 {count} 个，可见 {visible} 个，尺寸为 0 的 {zero} 个");
        return sb.ToString();
    }

    private static void Walk(DependencyObject node, int depth, bool ancestorsVisible, StringBuilder sb, ref int count, ref int visible, ref int zero)
    {
        count++;
        var fe = node as FrameworkElement;
        var selfVis = node is UIElement u ? u.Visibility : Visibility.Visible;
        var vis = ancestorsVisible && selfVis == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
        double w = fe?.ActualWidth ?? 0, h = fe?.ActualHeight ?? 0;
        if (vis == Visibility.Visible) visible++;
        if (vis == Visibility.Visible && (w <= 0.01 || h <= 0.01)) zero++;

        if (vis == Visibility.Visible && depth < DepthLimit)
        {
            var type = node.GetType().Name;
            var name = fe?.Name ?? "";
            var text = Describe(node);
            {
                sb.Append(new string(' ', depth * 2));
                sb.Append(type);
                if (!string.IsNullOrEmpty(name)) sb.Append('#').Append(name);
                sb.Append($" {w:F0}x{h:F0}");
                try
                {
                    var rootWin = Window.GetWindow(fe!);
                    if (rootWin is not null)
                    {
                        var origin = fe!.TransformToAncestor(rootWin).Transform(new Point(0, 0));
                        sb.Append($" @{origin.X:F0},{origin.Y:F0}");
                    }
                }
                catch { }
                if (!string.IsNullOrWhiteSpace(text)) sb.Append("  «").Append(text).Append('»');
                sb.AppendLine();
            }
        }

        int children = VisualTreeHelper.GetChildrenCount(node);
        for (int i = 0; i < children; i++)
            Walk(VisualTreeHelper.GetChild(node, i), depth + 1, vis == Visibility.Visible, sb, ref count, ref visible, ref zero);
    }

    private static string Describe(DependencyObject node) => node switch
    {
        TextBlock tb => Cut(tb.Text),
        Button b => Cut(b.Content as string ?? ""),
        CheckBox c => Cut(c.Content as string ?? ""),
        ComboBox cb => Cut(cb.Text),
        TextBox tx => Cut(tx.Text),
        _ => ""
    };

    private static string Cut(string s) => s.Length > 40 ? s[..40] + "…" : s.Replace("\n", " ");

    /// <summary>
    /// 树的遍历深度上限。默认 40，可用 --depth=N 放宽——
    /// 实测工具箱第 5 个页签的内容嵌套超过 40 层，被截断后"看不见"（不是没创建）。
    /// </summary>
    public static int DepthLimit { get; set; } = 40;

    /// <summary>可视子树节点数（调试用）。</summary>
    public static int CountVisual(DependencyObject root)
    {
        var n = 1;
        var c = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < c; i++) n += CountVisual(VisualTreeHelper.GetChild(root, i));
        return n;
    }

    /// <summary>按视觉树顺序列出所有 TabControl（--tab=N 用它定位）。</summary>
    public static List<TabControl> FindTabControls(DependencyObject root)
    {
        var list = new List<TabControl>();
        Walk(root);
        return list;

        void Walk(DependencyObject d)
        {
            if (d is TabControl tc) list.Add(tc);
            var n = VisualTreeHelper.GetChildrenCount(d);
            for (var i = 0; i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if (c is not null) Walk(c);
            }
        }
    }

    public static void AttachBindingTrace(StringBuilder sink)
    {
        try
        {
            PresentationTraceSources.Refresh();
            var src = PresentationTraceSources.DataBindingSource;
            src.Listeners.Add(new Sink(sink));
            src.Switch.Level = SourceLevels.Error | SourceLevels.Warning;
        }
        catch (Exception ex) { sink.AppendLine("绑定跟踪不可用：" + ex.Message); }
    }

    private sealed class Sink : TraceListener
    {
        private readonly StringBuilder _sb;
        public Sink(StringBuilder sb) => _sb = sb;
        public override void Write(string? message) { }
        public override void WriteLine(string? message)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
            if (message.Contains("error", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("错误", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("BindingExpression", StringComparison.OrdinalIgnoreCase))
                _sb.AppendLine("[BIND] " + message);
        }
    }
}
