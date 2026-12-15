using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GTBox.Core.Runtime;

namespace GTBox.App;

/// <summary>P1-1 / 04E：弹出式可拖动实时小地图（444×430），只读地图数据，不挤压游戏。</summary>
public partial class MapPopupWindow : Window
{
    private readonly Window _host;
    private readonly Func<RuntimeMapSnapshot?> _mapProvider;
    private bool _showImpassable;
    private bool _follow;
    private bool _showHidden = true;
    private double _zoom = 1.0;
    private double _cellSize = 24;
    private string _sig = "";
    private RuntimeMapSnapshot? _lastMap;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool _panning, _panMoved;
    private Point _panStart;
    private double _panStartH, _panStartV;

    public MapPopupWindow(Window host, Func<RuntimeMapSnapshot?> mapProvider, bool showImpassable, bool follow)
    {
        InitializeComponent();
        _host = host;
        _mapProvider = mapProvider;
        _showImpassable = showImpassable;
        _follow = follow;
        Owner = host;
        FollowCheck.IsChecked = _follow;
        HiddenCheck.IsChecked = _showHidden;
        ZoomOutButton.Click += (_, _) => ZoomBy(1 / 1.25);
        ZoomInButton.Click += (_, _) => ZoomBy(1.25);
        CloseButton.Click += (_, _) => Close();
        FollowCheck.Checked += (_, _) => { _follow = true; RefreshMap(); };
        FollowCheck.Unchecked += (_, _) => { _follow = false; };
        HiddenCheck.Checked += (_, _) => { _showHidden = true; RefreshMap(); };
        HiddenCheck.Unchecked += (_, _) => { _showHidden = false; RefreshMap(); };
        _timer.Tick += (_, _) => RefreshMap();
        Loaded += (_, _) =>
        {
            PositionNearHost();
            RefreshMap();
            _timer.Start();
        };
        Closed += (_, _) => _timer.Stop();
    }

    private void PositionNearHost()
    {
        var wa = SystemParameters.WorkArea;
        var desiredLeft = _host.Left - Width - 10;
        if (desiredLeft < wa.Left + 8) desiredLeft = _host.Left + 24;
        var desiredTop = _host.Top + 70;
        Left = Math.Max(wa.Left + 8, Math.Min(wa.Right - Width - 8, desiredLeft));
        Top = Math.Max(wa.Top + 8, Math.Min(wa.Bottom - Height - 8, desiredTop));
    }

    private void OnTitleMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left)
        {
            try { DragMove(); } catch { }
        }
    }

    private void ZoomBy(double factor)
    {
        _zoom = Math.Clamp(_zoom * factor, 0.5, 3.0);
        RefreshMap();
    }

    private void RefreshMap()
    {
        RuntimeMapSnapshot? snap;
        try { snap = _mapProvider(); } catch { return; }
        if (snap is null) { PopupStatus.Text = "实时地图：读取中…"; return; }
        _lastMap = snap;
        if (!snap.HasMap)
        {
            PopupImage.Source = null;
            PopupMarkers.Children.Clear();
            PopupCanvas.Width = 0; PopupCanvas.Height = 0;
            PopupStatus.Text = snap.Waiting ? "等待进入地图（标题/战斗无地图）" : ("实时地图不可用：" + snap.Error);
            _sig = "";
            return;
        }
        PopupStatus.Text = $"{snap.Name} · {snap.Width}×{snap.Height} · 事件 {snap.Events.Count} · 玩家 ({snap.PlayerX}, {snap.PlayerY}) · 缩放 {_zoom * 100:0}%";
        var sig = $"{snap.MapId}|{snap.Width}x{snap.Height}|{_zoom:F2}|{(_showImpassable ? 1 : 0)}";
        if (sig != _sig)
        {
            BuildImage(snap);
            _sig = sig;
        }
        UpdateMarkers(snap);
        if (_follow) CenterOnPlayer(snap);
    }

    private void BuildImage(RuntimeMapSnapshot snap)
    {
        var w = snap.Width;
        var h = snap.Height;
        var vw = PopupScroll.ActualWidth > 40 ? PopupScroll.ActualWidth : 416;
        var vh = PopupScroll.ActualHeight > 40 ? PopupScroll.ActualHeight : 296;
        var baseCell = Math.Min(36.0, Math.Min(vw / w, vh / h));
        if (baseCell <= 0) baseCell = 1;
        _cellSize = Math.Max(0.5, baseCell * _zoom);
        var cw = w * _cellSize;
        var ch = h * _cellSize;
        PopupCanvas.Width = cw; PopupCanvas.Height = ch;
        PopupMarkers.Width = cw; PopupMarkers.Height = ch;
        var dg = new DrawingGroup();
        var paper = new SolidColorBrush(Color.FromRgb(0xE4, 0xD8, 0xBF));
        var ink = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F));
        dg.Children.Add(new GeometryDrawing(paper, null, new RectangleGeometry(new Rect(0, 0, cw, ch))));
        if (_showImpassable)
        {
            var geo = new GeometryGroup { FillRule = FillRule.Nonzero };
            for (var y = 0; y < h; y++)
            {
                var x = 0;
                while (x < w)
                {
                    if (snap.Cells[y * w + x] != '0') { x++; continue; }
                    var start = x;
                    while (x < w && snap.Cells[y * w + x] == '0') x++;
                    geo.Children.Add(new RectangleGeometry(new Rect(start * _cellSize, y * _cellSize, (x - start) * _cellSize, _cellSize)));
                }
            }
            dg.Children.Add(new GeometryDrawing(ink, null, geo));
        }
        var img = new DrawingImage(dg);
        img.Freeze();
        PopupImage.Source = img;
        PopupImage.Width = cw; PopupImage.Height = ch;
    }

    private void UpdateMarkers(RuntimeMapSnapshot snap)
    {
        if (!snap.HasMap || _cellSize <= 0) return;
        PopupMarkers.Children.Clear();
        var cs = _cellSize;
        var ochre = new SolidColorBrush(Color.FromRgb(0xD8, 0xA0, 0x3A));
        var ink = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F));
        var red = new SolidColorBrush(Color.FromRgb(0xC8, 0x25, 0x1C));
        if (_showHidden)
        {
            var hidden = RuntimeMapAnalysis.FindHiddenPathCandidates(snap);
            foreach (var idx in hidden)
            {
                var fr = new System.Windows.Shapes.Rectangle
                {
                    Width = Math.Max(2, cs), Height = Math.Max(2, cs), Stroke = ochre, StrokeThickness = 1.5,
                    StrokeDashArray = new DoubleCollection { 2.2, 1.8 }, Fill = Brushes.Transparent
                };
                Canvas.SetLeft(fr, (idx % snap.Width) * cs + 0.5);
                Canvas.SetTop(fr, (idx / snap.Width) * cs + 0.5);
                PopupMarkers.Children.Add(fr);
            }
        }
        foreach (var ev in snap.Events)
        {
            if (ev.X < 0 || ev.Y < 0 || ev.X >= snap.Width || ev.Y >= snap.Height) continue;
            var sz = Math.Max(3.5, cs * 0.55);
            var sq = new System.Windows.Shapes.Rectangle { Width = sz, Height = sz, Fill = ochre, Stroke = ink, StrokeThickness = 1.2 };
            Canvas.SetLeft(sq, ev.X * cs + (cs - sz) / 2);
            Canvas.SetTop(sq, ev.Y * cs + (cs - sz) / 2);
            PopupMarkers.Children.Add(sq);
        }
        var r = Math.Max(4.5, cs * 0.48);
        var cx = (snap.PlayerX + 0.5) * cs;
        var cy = (snap.PlayerY + 0.5) * cs;
        var polygon = new System.Windows.Shapes.Polygon { Fill = red, Stroke = ink, StrokeThickness = 1.2 };
        double[] pts;
        if (snap.PlayerDirection == 2) pts = new[] { 0.0, r, -0.8 * r, -0.7 * r, 0.8 * r, -0.7 * r };
        else if (snap.PlayerDirection == 4) pts = new[] { -r, 0.0, 0.7 * r, -0.8 * r, 0.7 * r, 0.8 * r };
        else if (snap.PlayerDirection == 6) pts = new[] { r, 0.0, -0.7 * r, -0.8 * r, -0.7 * r, 0.8 * r };
        else pts = new[] { 0.0, -r, -0.8 * r, 0.7 * r, 0.8 * r, 0.7 * r };
        for (var i = 0; i < pts.Length; i += 2) polygon.Points.Add(new Point(cx + pts[i], cy + pts[i + 1]));
        PopupMarkers.Children.Add(polygon);
    }

    private void CenterOnPlayer(RuntimeMapSnapshot snap)
    {
        if (!snap.HasMap || _cellSize <= 0) return;
        var vw = PopupScroll.ViewportWidth > 0 ? PopupScroll.ViewportWidth : (PopupScroll.ActualWidth > 40 ? PopupScroll.ActualWidth : 416);
        var vh = PopupScroll.ViewportHeight > 0 ? PopupScroll.ViewportHeight : (PopupScroll.ActualHeight > 40 ? PopupScroll.ActualHeight : 296);
        var maxX = Math.Max(0, PopupCanvas.Width - vw);
        var maxY = Math.Max(0, PopupCanvas.Height - vh);
        var px = (snap.PlayerX + 0.5) * _cellSize;
        var py = (snap.PlayerY + 0.5) * _cellSize;
        PopupScroll.ScrollToHorizontalOffset(Math.Max(0, Math.Min(maxX, px - vw / 2)));
        PopupScroll.ScrollToVerticalOffset(Math.Max(0, Math.Min(maxY, py - vh / 2)));
    }

    // 小地图也支持鼠标左键拖动平移（不改变玩家/游戏状态）
    private void OnMapMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left) return;
        _panning = true;
        _panMoved = false;
        _panStart = e.GetPosition(PopupScroll);
        _panStartH = PopupScroll.HorizontalOffset;
        _panStartV = PopupScroll.VerticalOffset;
        PopupCanvas.CaptureMouse();
        e.Handled = true;
    }

    private void OnMapMouseMove(object sender, MouseEventArgs e)
    {
        if (!_panning) return;
        var p = e.GetPosition(PopupScroll);
        var dx = p.X - _panStart.X;
        var dy = p.Y - _panStart.Y;
        if (!_panMoved && (Math.Abs(dx) > 4 || Math.Abs(dy) > 4)) _panMoved = true;
        if (!_panMoved) return;
        PopupScroll.ScrollToHorizontalOffset(_panStartH - dx);
        PopupScroll.ScrollToVerticalOffset(_panStartV - dy);
    }

    private void OnMapMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_panning) return;
        _panning = false;
        PopupCanvas.ReleaseMouseCapture();
        if (_panMoved)
        {
            _follow = false;
            FollowCheck.IsChecked = false;
        }
        e.Handled = true;
    }
}
