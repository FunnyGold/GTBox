using System.IO;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace GTBox.App;

public sealed class BoolToVisibilityConverter : IValueConverter
{
    public bool Inverse { get; set; }
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var b = value is bool v && v;
        if (Inverse) b = !b;
        return b ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => value is Visibility v && v == Visibility.Visible;
}

public sealed class NullToVisibilityConverter : IValueConverter
{
    public bool Inverse { get; set; }
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var has = value is not null;
        if (Inverse) has = !has;
        return has ? Visibility.Visible : Visibility.Collapsed;
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class StringToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        try
        {
            var s = value as string;
            if (string.IsNullOrWhiteSpace(s)) return Brushes.Gray;
            var color = (Color)ColorConverter.ConvertFromString(s);
            return new SolidColorBrush(color);
        }
        catch { return Brushes.Gray; }
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class EmptyToVisibilityConverter : IValueConverter
{
    public bool ShowWhenEmpty { get; set; } = true;
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var empty = value is null || (value is string s && string.IsNullOrWhiteSpace(s)) ||
                    (value is int i && i == 0) || (value is System.Collections.ICollection c && c.Count == 0);
        if (ShowWhenEmpty) return empty ? Visibility.Visible : Visibility.Collapsed;
        return empty ? Visibility.Collapsed : Visibility.Visible;
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class CoverConverter : IValueConverter
{
    private sealed record Entry(DateTime WriteUtc, object? Image);
    private static readonly Dictionary<string, Entry> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object Sync = new();
    private static readonly HashSet<string> Pending = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SemaphoreSlim DecodeSlots = new(2, 2);

    /// <summary>后台有界解码完成（在工作线程触发）；Shell 用 Dispatcher 转 UI 后让对应卡片重新求值 CoverPath。</summary>
    public static event Action<string>? CoverReady;

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var path = value as string;
        if (!string.IsNullOrWhiteSpace(path) && System.IO.File.Exists(path))
        {
            try
            {
                var writeUtc = System.IO.File.GetLastWriteTimeUtc(path);
                lock (Sync)
                {
                    if (Cache.TryGetValue(path, out var hit) && hit.WriteUtc == writeUtc) return hit.Image!;
                    if (!Pending.Add(path)) return null!; // 同一张图已在后台队列/解码中，避免重复提交
                }
                _ = Task.Run(async () =>
                {
                    await DecodeSlots.WaitAsync().ConfigureAwait(false);
                    object? image = null;
                    try
                    {
                        // 后台线程：最多2张并发解码；读入内存流 + OnLoad + Freeze，不占用 UI 线程，也不锁文件。
                        var bytes = System.IO.File.ReadAllBytes(path);
                        using var ms = new System.IO.MemoryStream(bytes);
                        var bmp = new System.Windows.Media.Imaging.BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                        bmp.DecodePixelWidth = 320;
                        bmp.StreamSource = ms;
                        bmp.EndInit();
                        bmp.Freeze();
                        image = bmp;
                    }
                    catch { image = null; }
                    finally
                    {
                        lock (Sync)
                        {
                            // 失败也缓存 null（同一 mtime 不反复重试）；文件更新后 writeUtc 变化会重新排队。
                            Cache[path] = new Entry(writeUtc, image);
                            // 静态缓存有界：最多保留256项，超限淘汰最早修改时间的旧封面，避免长期大量换封面内存增长。
                            if (Cache.Count > 256)
                            {
                                foreach (var oldKey in Cache.OrderBy(kv => kv.Value.WriteUtc).Take(Cache.Count - 192).Select(kv => kv.Key).ToList())
                                    Cache.Remove(oldKey);
                            }
                            Pending.Remove(path);
                        }
                        DecodeSlots.Release();
                    }
                    if (image is not null) { try { CoverReady?.Invoke(path); } catch { } }
                });
                return null!;
            }
            catch { }
        }
        return null!;
    }
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class PercentConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value is double d ? $"{d:F0}%" : "0%";
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
}
