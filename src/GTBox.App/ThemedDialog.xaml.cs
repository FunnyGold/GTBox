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
        Loaded += (_, _) => OkButton.Focus();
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
