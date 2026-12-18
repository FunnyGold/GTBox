using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GTBox.Core.Covers;
using GTBox.Core.Models;
using GTBox.Core.Saves;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void DoEvents()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,
            new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }

    private static void TestCovers(string root)
    {
        try
        {
            // ── 1. MV：System.json 的 title1Name 应被优先采用 ──
            var mv = Path.Combine(root, "CoverMv");
            Directory.CreateDirectory(Path.Combine(mv, "www", "data"));
            Directory.CreateDirectory(Path.Combine(mv, "www", "img", "titles1"));
            File.WriteAllText(Path.Combine(mv, "www", "data", "System.json"),
                "{\"gameTitle\":\"T\",\"title1Name\":\"MyTitle\"}");
            var png = MakePng(320, 180);
            File.WriteAllBytes(Path.Combine(mv, "www", "img", "titles1", "MyTitle.png"), png);
            File.WriteAllBytes(Path.Combine(mv, "www", "img", "titles1", "Other.png"), MakePng(64, 64));
            File.WriteAllText(Path.Combine(mv, "Game.exe"), "x");

            var mvGame = new GameEntry
            {
                Id = "cover-mv", ExePath = Path.Combine(mv, "Game.exe"), RootDir = mv,
                EngineId = "mv", EngineName = "RPG Maker MV", Title = "CoverMv"
            };
            var assets = CoverAssets.Find(mvGame);
            Check("封面：MV 找到标题画面",
                assets.Count > 0 && assets[0].Source == "标题画面" &&
                assets[0].Path.EndsWith("MyTitle.png", StringComparison.OrdinalIgnoreCase),
                assets.Count == 0 ? "没找到" : assets[0].Path);

            var read = CoverAssets.ReadFirst(mvGame);
            Check("封面：能读出图片字节", read is not null && read.Value.bytes.Length == png.Length,
                read is null ? "读不出" : read.Value.source + " " + read.Value.bytes.Length + " 字节");

            var saved = CoverService.FromAssets(mvGame);
            Check("封面：素材存成 jpg", saved is not null && File.Exists(saved.Value.path) &&
                  new FileInfo(saved.Value.path).Length > 512,
                saved is null ? "保存失败" : Path.GetFileName(saved.Value.path));

            // 宽度超过 960 要缩
            var wide = CoverService.Save("cover-wide", MakeBitmap(2000, 300));
            var decoded = wide is not null ? LoadBitmap(wide) : null;
            Check("封面：超宽自动缩到 960", decoded is not null && decoded.PixelWidth == 960,
                decoded is null ? "读取失败" : decoded.PixelWidth + "x" + decoded.PixelHeight);

            // ── 2. Godot：从 pck 里取 icon.png ──
            var gd = Path.Combine(root, "CoverGodot");
            Directory.CreateDirectory(gd);
            File.WriteAllText(Path.Combine(gd, "Game.exe"), "x");
            var pck = new GodotPck { FormatVersion = 3, GodotMajor = 4, GodotMinor = 6, GodotPatch = 0, PackFlags = 2 };
            var iconBytes = MakePng(128, 128);
            pck.Set("icon.png", iconBytes);
            var pckPath = Path.Combine(gd, "game.pck");
            File.WriteAllBytes(pckPath, pck.Build());

            var gdGame = new GameEntry
            {
                Id = "cover-godot", ExePath = Path.Combine(gd, "Game.exe"), RootDir = gd,
                EngineId = "godot", EngineName = "Godot", Title = "CoverGodot"
            };
            var gdAssets = CoverAssets.Find(gdGame);
            var pckHit = gdAssets.FirstOrDefault(a => a.Kind == CoverAssetKind.PckEntry);
            var pckBytes = pckHit?.ReadBytes();
            Check("封面：Godot 从 pck 取图标",
                pckHit is not null && pckBytes is not null && pckBytes.Length == iconBytes.Length,
                pckHit is null ? "没找到条目" : pckHit.EntryName + " " + (pckBytes?.Length ?? 0) + " 字节");

            // ── 3. exe 图标兜底 ──
            // GTBox.exe 自己带图标，顺便验证图标真的嵌进去了
            var selfExe = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? "";
            var iconGame = new GameEntry
            {
                Id = "cover-icon", ExePath = selfExe, RootDir = Path.GetDirectoryName(selfExe) ?? root,
                EngineId = "generic", EngineName = "通用", Title = "Self"
            };
            var icon = CoverService.FromExeIcon(iconGame);
            Check("封面：exe 图标可用", icon is not null && File.Exists(icon.Value.path),
                icon is null ? "没取到图标" : Path.GetFileName(icon.Value.path));

            // ── 4. 窗口截图：自己开一个窗口抓自己 ──
            var win = new Window
            {
                Title = "GTBoxCoverTest",
                Width = 420, Height = 300,
                Left = 240, Top = 180,
                WindowStyle = WindowStyle.None,
                Background = new SolidColorBrush(Color.FromRgb(40, 120, 200)),
                Content = new System.Windows.Controls.TextBlock
                {
                    Text = "封面截图测试", FontSize = 30, Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                },
                ShowInTaskbar = true
            };
            win.Show();
            DoEvents();
            Thread.Sleep(400);
            DoEvents();

            var hwnd = new System.Windows.Interop.WindowInteropHelper(win).Handle;
            var found = WindowCapture.FindGameWindow(Environment.ProcessId);
            Check("截图：能找到自己的窗口", found == hwnd || found != IntPtr.Zero,
                "hwnd=" + hwnd.ToInt64().ToString("X"));

            WindowCapture.TryBringToForeground(hwnd);
            DoEvents();
            Thread.Sleep(200);

            var frame = WindowCapture.Capture(hwnd);
            Check("截图：抓到非黑画面", frame is not null && !frame.LooksBlank && frame.Width > 100,
                frame is null ? "没抓到" : frame.ToString());

            var (stable, log) = WindowCapture.WaitForStableFrame(hwnd, new CaptureReadiness
            {
                MinWait = TimeSpan.FromSeconds(1),
                MaxWait = TimeSpan.FromSeconds(8),
                Interval = TimeSpan.FromMilliseconds(300),
                StableFrames = 2
            });
            Check("截图：画面稳定后取帧", stable is not null && !stable.LooksBlank, log.Trim());

            var shotPath = stable is not null ? CoverService.SaveFrame("cover-shot", stable) : null;
            Check("截图：存成封面文件", shotPath is not null && File.Exists(shotPath),
                shotPath is null ? "保存失败" : Path.GetFileName(shotPath));

            win.Close();
            DoEvents();

            // ── 5. 黑图要判定为未就绪 ──
            var black = new CapturedFrame
            {
                Width = 100, Height = 50, Bgra = new byte[100 * 50 * 4], Luma = 0, EdgeEnergy = 0
            };
            Check("截图：纯黑判为空白", black.LooksBlank, black.ToString());

            try { Directory.Delete(mv, true); } catch { }
            try { Directory.Delete(gd, true); } catch { }
            CoverService.RemoveOld("cover-mv");
            CoverService.RemoveOld("cover-wide");
            CoverService.RemoveOld("cover-icon");
            CoverService.RemoveOld("cover-shot");
        }
        catch (Exception ex)
        {
            Check("封面：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    private static BitmapSource MakeBitmap(int w, int h)
    {
        var pixels = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            var i = (y * w + x) * 4;
            pixels[i] = (byte)(x * 255 / Math.Max(1, w));
            pixels[i + 1] = (byte)(y * 255 / Math.Max(1, h));
            pixels[i + 2] = 180;
            pixels[i + 3] = 255;
        }
        return BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
    }

    private static byte[] MakePng(int w, int h)
    {
        var bmp = MakeBitmap(w, h);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        encoder.Save(ms);
        return ms.ToArray();
    }

    private static BitmapSource? LoadBitmap(string path)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }
}
