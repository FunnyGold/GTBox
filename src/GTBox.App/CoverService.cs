using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GTBox.Core;
using GTBox.Core.Covers;
using GTBox.Core.Models;

namespace GTBox.App;

/// <summary>
/// 封面：优先用游戏自己的素材（标题画面 / 包内图标 / 程序图标），
/// 没有再截图。所有图片统一缩到 960 宽存在 data\covers 下。
/// </summary>
public static class CoverService
{
    public const int MaxWidth = 960;

    public static string Dir => Path.Combine(AppPaths.DataDir, "covers");

    /// <summary>文件名带时间戳：换封面时路径会变，界面绑定才会刷新（不会被 WPF 的位图缓存卡住）。</summary>
    public static string FileFor(string gameId, string ext)
        => Path.Combine(Dir, gameId + "-" + DateTime.Now.ToString("yyyyMMddHHmmssfff") + ext);

    /// <summary>清掉这个游戏以前的封面文件（换封面时避免留垃圾）。</summary>
    public static void RemoveOld(string gameId)
    {
        try
        {
            if (!Directory.Exists(Dir)) return;
            foreach (var f in Directory.EnumerateFiles(Dir, gameId + "-*"))
            {
                try { File.Delete(f); } catch { }
            }
        }
        catch { }
    }

    // ───────────────────────── 素材 ─────────────────────────

    /// <summary>用游戏素材生成封面。失败返回 null。</summary>
    public static (string path, string source)? FromAssets(GameEntry game)
    {
        var found = CoverAssets.ReadFirst(game);
        if (found is null) return null;
        var (bytes, source) = found.Value;
        var bmp = Decode(bytes);
        if (bmp is null) return null;
        var path = Save(game.Id, bmp, ".jpg");
        return path is null ? null : (path, source);
    }

    /// <summary>用 exe 内嵌图标生成封面（素材都没有时的兜底）。</summary>
    public static (string path, string source)? FromExeIcon(GameEntry game)
    {
        try
        {
            if (string.IsNullOrEmpty(game.ExePath) || !File.Exists(game.ExePath)) return null;
            var large = new IntPtr[1];
            var small = new IntPtr[1];
            var n = ExtractIconEx(game.ExePath, 0, large, small, 1);
            var hIcon = large[0] != IntPtr.Zero ? large[0] : small[0];
            if (n <= 0 || hIcon == IntPtr.Zero) return null;
            try
            {
                var src = Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                var path = Save(game.Id, src, ".png");
                return path is null ? null : (path, "程序图标");
            }
            finally
            {
                DestroyIcon(hIcon);
                if (small[0] != IntPtr.Zero && small[0] != hIcon) DestroyIcon(small[0]);
            }
        }
        catch { return null; }
    }

    /// <summary>用户自己挑一张图当封面（会缩放进 covers 目录，不动原文件）。</summary>
    public static string? FromFile(GameEntry game, string file)
    {
        try
        {
            var bytes = File.ReadAllBytes(file);
            var bmp = Decode(bytes);
            return bmp is null ? null : Save(game.Id, bmp, ".jpg");
        }
        catch { return null; }
    }

    // ───────────────────────── 截图 ─────────────────────────

    /// <summary>在跑着的游戏里找到主窗口。</summary>
    public static (int pid, IntPtr hwnd)? FindRunningWindow(GameEntry game)
    {
        try
        {
            var exe = Path.GetFileNameWithoutExtension(game.ExePath);
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (!p.ProcessName.Equals(exe, StringComparison.OrdinalIgnoreCase)) continue;
                    var hwnd = WindowCapture.FindGameWindow(p.Id);
                    if (hwnd != IntPtr.Zero) return (p.Id, hwnd);
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        catch { }
        return null;
    }

    /// <summary>等画面稳定后截图存成封面。</summary>
    public static (string? path, string log) CaptureFromWindow(GameEntry game, IntPtr hwnd,
        CaptureReadiness? options = null, CancellationToken ct = default)
    {
        if (hwnd == IntPtr.Zero) return (null, "找不到游戏窗口");
        WindowCapture.TryBringToForeground(hwnd);
        var (frame, log) = WindowCapture.WaitForStableFrame(hwnd, options, ct);
        if (frame is null) return (null, log + "没有抓到可用画面");
        var path = SaveFrame(game.Id, frame);
        return path is null ? (null, log + "保存失败") : (path, log + $"已保存 {frame.Width}x{frame.Height}");
    }

    public static string? SaveFrame(string gameId, CapturedFrame frame)
    {
        try
        {
            var stride = frame.Width * 4;
            var bmp = BitmapSource.Create(frame.Width, frame.Height, 96, 96,
                PixelFormats.Bgra32, null, frame.Bgra, stride);
            bmp.Freeze();
            return Save(gameId, bmp, ".jpg");
        }
        catch { return null; }
    }

    // ───────────────────────── 通用 ─────────────────────────

    private static BitmapImage? Decode(byte[] bytes)
    {
        try
        {
            using var ms = new MemoryStream(bytes);
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.StreamSource = ms;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }

    /// <summary>缩放（最宽 960）+ 存盘，返回最终路径。</summary>
    public static string? Save(string gameId, BitmapSource source, string ext = ".jpg")
    {
        try
        {
            Directory.CreateDirectory(Dir);
            RemoveOld(gameId);

            BitmapSource output = source;
            if (source.PixelWidth > MaxWidth)
            {
                var scale = (double)MaxWidth / source.PixelWidth;
                output = new TransformedBitmap(source, new ScaleTransform(scale, scale));
                output.Freeze();
            }

            BitmapEncoder encoder = ext.Equals(".png", StringComparison.OrdinalIgnoreCase)
                ? new PngBitmapEncoder()
                : new JpegBitmapEncoder { QualityLevel = 85 };
            encoder.Frames.Add(BitmapFrame.Create(output));

            var path = FileFor(gameId, ext);
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                encoder.Save(fs);

            var info = new FileInfo(path);
            if (!info.Exists || info.Length < 512) return null;
            Log.Info($"封面已保存：{path}（{output.PixelWidth}x{output.PixelHeight}，{info.Length / 1024} KB）");
            return path;
        }
        catch (Exception ex)
        {
            Log.Warn("保存封面失败：" + ex.Message);
            return null;
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(string file, int index, IntPtr[] large, IntPtr[] small, uint count);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
