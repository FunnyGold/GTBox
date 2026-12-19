using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GTBox.App.Ocr;

namespace GTBox.App.Views;

/// <summary>H1-M2：全屏半透明遮罩，鼠标拖拽选择物理屏幕区域；Esc/右键取消。关闭前不截图。</summary>
public partial class RegionSelectOverlay : Window
{
    private Point _startDip;
    private bool _dragging;
    public PixelRect? SelectedRect { get; private set; }

    public RegionSelectOverlay()
    {
        InitializeComponent();
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = SystemParameters.VirtualScreenWidth;
        Height = SystemParameters.VirtualScreenHeight;
        MouseRightButtonUp += (_, _) => Close();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; SelectedRect = null; Close(); }
        };
        Loaded += (_, _) =>
        {
            HintText.Text = $"拖动框选要翻译的区域 · 虚拟屏幕 {Width:0}×{Height:0} DIP";
            Activate();
        };
    }

    private void OnCanvasMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        _startDip = e.GetPosition(RootCanvas);
        _dragging = true;
        RootCanvas.CaptureMouse();
        UpdateRect(_startDip);
    }

    private void OnCanvasMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging) return;
        UpdateRect(e.GetPosition(RootCanvas));
    }

    private void OnCanvasMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _dragging = false;
        RootCanvas.ReleaseMouseCapture();
        var end = e.GetPosition(RootCanvas);
        var left = Math.Min(_startDip.X, end.X);
        var top = Math.Min(_startDip.Y, end.Y);
        var right = Math.Max(_startDip.X, end.X);
        var bottom = Math.Max(_startDip.Y, end.Y);
        if (right - left < 6 || bottom - top < 6)
        {
            HintText.Text = "选区太小（至少 6×6），请重新拖动，或按 Esc 取消。";
            SelectionRect.Visibility = Visibility.Collapsed;
            return;
        }
        try
        {
            var tl = RootCanvas.PointToScreen(new Point(left, top));
            var br = RootCanvas.PointToScreen(new Point(right, bottom));
            var x = (int)Math.Round(Math.Min(tl.X, br.X));
            var y = (int)Math.Round(Math.Min(tl.Y, br.Y));
            var w = (int)Math.Round(Math.Abs(br.X - tl.X));
            var h = (int)Math.Round(Math.Abs(br.Y - tl.Y));
            if (w < 4 || h < 4) { HintText.Text = "选区太小，请重新拖动。"; return; }
            SelectedRect = new PixelRect(x, y, w, h);
        }
        catch (Exception ex)
        {
            HintText.Text = "坐标换算失败：" + ex.Message;
            return;
        }
        Close();
    }

    private void UpdateRect(Point current)
    {
        var left = Math.Min(_startDip.X, current.X);
        var top = Math.Min(_startDip.Y, current.Y);
        Canvas.SetLeft(SelectionRect, left);
        Canvas.SetTop(SelectionRect, top);
        SelectionRect.Width = Math.Abs(current.X - _startDip.X);
        SelectionRect.Height = Math.Abs(current.Y - _startDip.Y);
        SelectionRect.Visibility = Visibility.Visible;
        HintText.Text = $"选区 {SelectionRect.Width:0}×{SelectionRect.Height:0} DIP · 松开鼠标后识别（Esc 取消）";
    }
}
