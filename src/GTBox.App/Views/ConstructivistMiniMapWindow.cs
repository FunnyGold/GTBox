using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GTBox.Core.Runtime;

namespace GTBox.App;

/// <summary>
/// 新前端 04E 实时小地图浮窗首版：独立顶层小窗，每250ms从 mapProvider 读取 RuntimeMapSnapshot，
/// 只读绘制可通行网格、玩家与事件标记并显示摘要；支持拖动/关闭，不读取旧 MapPopupWindow 视觉树。
/// </summary>
public sealed class ConstructivistMiniMapWindow : Window
{
    private static readonly Brush Ink = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F));
    private static readonly Brush Paper = new SolidColorBrush(Color.FromRgb(0xEF, 0xE6, 0xD4));
    private static readonly Brush Card = new SolidColorBrush(Color.FromRgb(0xF5, 0xEE, 0xE0));
    private static readonly Brush Signal = new SolidColorBrush(Color.FromRgb(0xC8, 0x25, 0x1C));
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x6E, 0x67, 0x58));
    private static readonly Brush Ochre = new SolidColorBrush(Color.FromRgb(0xD8, 0xA0, 0x3A));
    private static readonly FontFamily HeadingFont = new FontFamily("Arial Black, Microsoft YaHei");
    private static readonly FontFamily MonoFont = new FontFamily("Consolas");

    private readonly Func<RuntimeMapSnapshot?> _mapProvider;
    private readonly Canvas _canvas = new() { Background = Card };
    private readonly Border _frame;
    private readonly ScrollViewer _canvasScroll;
    private readonly TextBlock _zoomLabel = new() { Text = "100%", Foreground = Ink, FontFamily = MonoFont, FontSize = 10, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 5, 0) };
    private readonly TextBlock _info = new() { Foreground = Muted, FontSize = 10, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0), LineHeight = 16 };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private string _sig = "";
    private double _zoom = 1.0;

    public ConstructivistMiniMapWindow(Func<RuntimeMapSnapshot?> mapProvider)
    {
        _mapProvider = mapProvider;
        Title = "GTBox · 实时小地图";
        Width = 334;
        Height = 302;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        FontFamily = new FontFamily("Microsoft YaHei");

        _frame = new Border
        {
            Background = Card, BorderBrush = Ink, BorderThickness = new Thickness(2), Padding = new Thickness(2),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
            Child = _canvas
        };
        _canvasScroll = new ScrollViewer
        {
            Content = _frame, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            MaxWidth = 292, MaxHeight = 172
        };

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var header = new Border { Background = Ink, Padding = new Thickness(10, 6, 8, 6) };
        var headerGrid = new Grid();
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.Children.Add(new TextBlock { Text = "GTBOX · 实时小地图", Foreground = Brushes.White, FontFamily = HeadingFont, FontWeight = FontWeights.Bold, FontSize = 12 });
        var close = new TextBlock { Text = "×", Foreground = Brushes.White, FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(8, 0, 0, 0), Cursor = Cursors.Hand };
        close.MouseLeftButtonUp += (_, _) => Close();
        Grid.SetColumn(close, 1);
        headerGrid.Children.Add(close);
        header.Child = headerGrid;
        header.MouseLeftButtonDown += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed)
            {
                try { DragMove(); } catch { }
            }
        };
        Grid.SetRow(header, 0);
        grid.Children.Add(header);
        var body = new StackPanel { Margin = new Thickness(8, 8, 8, 8) };
        var zoomRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 0, 4) };
        var zoomOut = new TextBlock { Text = "−", Foreground = Ink, FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(4, 0, 4, 0), Cursor = Cursors.Hand, ToolTip = "缩小地图" };
        zoomOut.MouseLeftButtonUp += (_, e) => { AdjustZoom(-0.25); e.Handled = true; };
        var zoomIn = new TextBlock { Text = "＋", Foreground = Ink, FontSize = 14, FontWeight = FontWeights.Bold, Margin = new Thickness(4, 0, 4, 0), Cursor = Cursors.Hand, ToolTip = "放大地图" };
        zoomIn.MouseLeftButtonUp += (_, e) => { AdjustZoom(0.25); e.Handled = true; };
        var zoomReset = new TextBlock { Text = "复位", Foreground = Muted, FontSize = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 2, 0), Cursor = Cursors.Hand, ToolTip = "100% 缩放" };
        zoomReset.MouseLeftButtonUp += (_, e) => { _zoom = 1.0; _zoomLabel.Text = "100%"; _sig = ""; RefreshMap(); e.Handled = true; };
        zoomRow.Children.Add(new TextBlock { Text = "缩放", Foreground = Muted, FontSize = 10, VerticalAlignment = VerticalAlignment.Center });
        zoomRow.Children.Add(zoomOut);
        zoomRow.Children.Add(_zoomLabel);
        zoomRow.Children.Add(zoomIn);
        zoomRow.Children.Add(zoomReset);
        body.Children.Add(zoomRow);
        body.Children.Add(_canvasScroll);
        body.Children.Add(_info);
        Grid.SetRow(body, 1);
        grid.Children.Add(body);
        Content = new Border { Background = Paper, BorderBrush = Ink, BorderThickness = new Thickness(2), Child = grid };

        _timer.Tick += (_, _) => RefreshMap();
        Loaded += (_, _) => { RefreshMap(); _timer.Start(); };
        Closed += (_, _) => _timer.Stop();
    }

    private void RefreshMap()
    {
        RuntimeMapSnapshot? snap;
        try { snap = _mapProvider(); }
        catch (Exception ex) { ShowMessage("地图读取失败：" + ex.Message); return; }
        if (snap is null || snap.Waiting) { ShowMessage("等待实时地图数据…"); return; }
        if (!snap.Ok || snap.Width <= 0 || snap.Height <= 0) { ShowMessage(string.IsNullOrWhiteSpace(snap.Error) ? "暂未获取到实时地图" : "地图不可用：" + snap.Error); return; }
        var total = snap.Width * snap.Height;
        var cells = snap.Cells ?? "";
        if (cells.Length != total || total > 12000 || snap.Width > 300 || snap.Height > 300) { ShowMessage($"{snap.Name}（#{snap.MapId}）· {snap.Width}×{snap.Height} · 地图过大，仅摘要"); return; }
        var events = snap.Events ?? new List<RuntimeMapEvent>();
        var sig = $"{snap.MapId}|{snap.Width}x{snap.Height}|{snap.PlayerX},{snap.PlayerY}|{events.Count}|{cells.GetHashCode()}|{_zoom:0.##}";
        var dir = snap.PlayerDirection switch { 2 => "下", 4 => "左", 6 => "右", 8 => "上", _ => snap.PlayerDirection.ToString() };
        _info.Text = $"{snap.Name}（#{snap.MapId}）· 玩家 ({snap.PlayerX},{snap.PlayerY}) 朝{dir} · 事件 {events.Count}（可触发 {events.Count(e => e.CanTrigger)}）\n浅=可通行 · 墨=不可通行 · 红=玩家 · 赭=事件";
        if (sig == _sig) return;
        _sig = sig;
        _canvas.Children.Clear();
        _canvasScroll.Visibility = Visibility.Visible;
        var cell = Math.Min(24.0, Math.Min(292.0 / snap.Width, 172.0 / snap.Height)) * _zoom;
        if (cell < 2.0) cell = 2.0;
        _canvas.Width = snap.Width * cell;
        _canvas.Height = snap.Height * cell;
        // 小地图内容小时收紧窗口高度，避免底部大片空白；大地图仍用最大高度。
        var visibleHeight = Math.Min(172.0, _canvas.Height + 4);
        var desiredHeight = Math.Max(228.0, Math.Min(302.0, 132.0 + visibleHeight));
        if (Math.Abs(Height - desiredHeight) > 1.0) Height = desiredHeight;
        for (var y = 0; y < snap.Height; y++)
        {
            for (var x = 0; x < snap.Width; x++)
            {
                var pass = cells[y * snap.Width + x] == '1';
                var rect = new System.Windows.Shapes.Rectangle { Width = cell + 0.2, Height = cell + 0.2, Fill = pass ? Card : Ink, StrokeThickness = 0 };
                Canvas.SetLeft(rect, x * cell);
                Canvas.SetTop(rect, y * cell);
                _canvas.Children.Add(rect);
            }
        }
        foreach (var ev in events)
        {
            if (ev.X < 0 || ev.Y < 0 || ev.X >= snap.Width || ev.Y >= snap.Height) continue;
            var marker = new System.Windows.Shapes.Rectangle
            {
                Width = Math.Max(4, cell * 0.72), Height = Math.Max(4, cell * 0.72), Fill = Ochre, Stroke = Ink, StrokeThickness = 1,
                ToolTip = $"#{ev.Id} {ev.Name} ({ev.X},{ev.Y}) {ev.TriggerLabel}"
            };
            Canvas.SetLeft(marker, ev.X * cell + cell * 0.14);
            Canvas.SetTop(marker, ev.Y * cell + cell * 0.14);
            Panel.SetZIndex(marker, 2);
            _canvas.Children.Add(marker);
        }
        var player = new System.Windows.Shapes.Rectangle { Width = Math.Max(5, cell * 0.9), Height = Math.Max(5, cell * 0.9), Fill = Signal, Stroke = Brushes.White, StrokeThickness = 1, ToolTip = $"玩家 ({snap.PlayerX},{snap.PlayerY})" };
        Canvas.SetLeft(player, snap.PlayerX * cell + cell * 0.05);
        Canvas.SetTop(player, snap.PlayerY * cell + cell * 0.05);
        Panel.SetZIndex(player, 3);
        _canvas.Children.Add(player);
        _frame.Visibility = Visibility.Visible;
    }

    private void ShowMessage(string text)
    {
        _sig = "";
        _canvas.Children.Clear();
        _canvas.Width = 0;
        _canvas.Height = 0;
        _canvasScroll.Visibility = Visibility.Collapsed;
        if (Math.Abs(Height - 228.0) > 1.0) Height = 228.0;
        _frame.Visibility = Visibility.Collapsed;
        _info.Text = text;
    }

    private void AdjustZoom(double delta)
    {
        _zoom = Math.Clamp(_zoom + delta, 0.5, 3.0);
        _zoomLabel.Text = $"{_zoom * 100:0}%";
        _sig = "";
        RefreshMap();
    }
}
