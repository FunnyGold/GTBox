using System.Windows;
using System.Windows.Input;

namespace GTBox.App;

/// <summary>自绘对话框，替代系统 MessageBox。</summary>
public partial class ThemedDialog : Window
{
    private ThemedDialog(string title, string message, string okText, string? cancelText)
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;
        OkButton.Content = okText;

        if (cancelText is null)
        {
            CancelButton.Visibility = Visibility.Collapsed;
        }
        else
        {
            CancelButton.Content = cancelText;
        }

        OkButton.Click += (_, _) => DialogResult = true;
        CancelButton.Click += (_, _) => DialogResult = false;
        Loaded += (_, _) => { FitToMessage(); OkButton.Focus(); };
    }

    /// <summary>
    /// 更新说明/错误详情可能很长：按文本实际换行高度决定内容区高度（上限约一屏），超出时仅内容区滚动，
    /// 标题栏与底部按钮永不裁剪/不超出屏幕。
    /// </summary>
    private void FitToMessage()
    {
        var work = SystemParameters.WorkArea;
        var workHeight = work.Height;
        if (double.IsNaN(workHeight) || workHeight < 320) workHeight = 720;
        var maxMessage = Math.Max(80, workHeight - 220);
        var contentWidth = Math.Max(180, Width - 78);
        MessageText.Measure(new Size(contentWidth, double.PositiveInfinity));
        var wanted = MessageText.DesiredSize.Height;
        if (double.IsNaN(wanted) || wanted < 24) wanted = 24;
        var scrollHeight = Math.Min(wanted, maxMessage);
        MessageScroll.Height = scrollHeight;
        // 标题约 42、标题-内容间距 20、按钮区约 74、边框 6，外加余量，确保按钮完全在窗口内。
        Height = Math.Min(Math.Max(280, workHeight - 48), Math.Ceiling(scrollHeight + 180));
        // 高度是在 Loaded 时才按内容确定的：CenterOwner 只按初始高度居中，这里重新居中并夹回工作区，避免长通知把窗口顶出屏幕底部。
        var centerX = Owner is { IsLoaded: true } ? Owner.Left + Owner.ActualWidth / 2 : work.Left + work.Width / 2;
        var centerY = Owner is { IsLoaded: true } ? Owner.Top + Owner.ActualHeight / 2 : work.Top + work.Height / 2;
        Left = Math.Max(work.Left + 12, Math.Min(centerX - Width / 2, work.Right - Width - 12));
        Top = Math.Max(work.Top + 12, Math.Min(centerY - Height / 2, work.Bottom - Height - 12));
    }

    public static bool Confirm(Window? owner, string message, string title = "确认")
    {
        var d = new ThemedDialog(title, message, "确定", "取消") { Owner = owner };
        return d.ShowDialog() == true;
    }

    public static void Info(Window? owner, string message, string title = "GTBox")
    {
        var d = new ThemedDialog(title, message, "知道了", null) { Owner = owner };
        d.ShowDialog();
    }

    public static void Error(Window? owner, string message, string title = "GTBox — 出错了")
    {
        var d = new ThemedDialog(title, message, "知道了", null) { Owner = owner };
        d.ShowDialog();
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Escape or Key.Enter)
        {
            DialogResult = e.Key == Key.Enter ? true : DialogResult;
            Close();
        }
    }

    private void OnDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }
}
