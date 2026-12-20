using System.IO;
using System.Diagnostics;
using System.Text;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;
using Windows.Storage.Streams;

namespace GTBox.App.Ocr;

/// <summary>
/// OCR 兜底通道：拿不到文本的游戏（加密 pck、Unity、未知引擎）用「截屏 → 识别 → 查词典」顶上。
///
/// 这是对标参考软件（游戏一键汉化工具用 PP-OCR onnx）的兜底路线；
/// GTBox 直接用 Windows 自带的 <c>Windows.Media.Ocr</c>，免模型、免第三方依赖。
/// 只读屏幕，不碰游戏进程。
/// </summary>
public static class OcrService
{
    /// <summary>
    /// 兼容旧调用方（命令行诊断/自检）的最近一次识别诊断。F-11：这是共享静态状态，只供旧的兼容入口写入，
    /// 新代码请使用 <see cref="RecognizePngDetailedAsync"/> 返回的每次调用独立结果，不要再读它做成功/失败判定。
    /// </summary>
    public static string? LastError { get; private set; }

    /// <summary>本机可用的识别语言（如 zh-Hans-CN / ja / en-US）。</summary>
    public static IReadOnlyList<string> AvailableLanguages()
    {
        try
        {
            return OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag).ToList();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>挑一个能用的引擎：优先要求语言，其次中文，再次日文，最后第一个可用。</summary>
    public static OcrEngine? CreateEngine(string? prefer = null)
    {
        foreach (var tag in new[] { prefer, "zh-Hans-CN", "zh-Hant-TW", "ja", "en-US" })
        {
            if (string.IsNullOrWhiteSpace(tag)) continue;
            try
            {
                var engine = OcrEngine.TryCreateFromLanguage(new Language(tag));
                if (engine is not null) return engine;
            }
            catch { }
        }
        try { return OcrEngine.TryCreateFromUserProfileLanguages(); }
        catch { return null; }
    }

    /// <summary>
    /// 识别位图文件（png/jpg）。
    /// 注意：不要用 <c>StorageFile.GetFileFromPathAsync</c> —— 非打包应用里它对任意路径会抛
    /// UnauthorizedAccessException（WinRT 的"文件代理"限制）。自己读字节再走内存流最稳。
    /// </summary>
    public static async Task<List<OcrLineText>> RecognizeFileAsync(string imagePath, string? preferLang = null)
    {
        try
        {
            var bytes = File.ReadAllBytes(imagePath);
            return await RecognizePngAsync(bytes, preferLang);
        }
        catch (Exception ex)
        {
            LastError = "读图失败：" + ex.GetType().Name + "：" + ex.Message;
            return new List<OcrLineText>();
        }
    }

    /// <summary>识别 PNG 字节（游戏窗口截图直接走这个，不落盘）。</summary>
    public static async Task<List<OcrLineText>> RecognizePngAsync(byte[] png, string? preferLang = null)
    {
        // 兼容包装：旧调用方仍读 LastError；并发/超时场景的新调用方应直接使用 RecognizePngDetailedAsync。
        var outcome = await RecognizePngDetailedAsync(png, preferLang);
        LastError = outcome.Ok ? outcome.Diagnostics : (outcome.Error ?? "");
        return outcome.Lines.ToList();
    }

    /// <summary>
    /// F-11：识别 PNG 字节的结构化入口。每次调用返回独立结果对象（成功与否、异常信息、诊断都在对象里），
    /// 不写也不依赖共享静态 <see cref="LastError"/>，因此并发调用或超时后的迟到结果不会互相污染诊断。
    /// 异常在本次结果中返回，不向调用方抛出。
    /// </summary>
    public static async Task<OcrEngineResult> RecognizePngDetailedAsync(byte[]? png, string? preferLang = null)
    {
        static OcrEngineResult Failure(string error) => new() { Ok = false, Error = error, Diagnostics = error };

        if (png is null || png.Length == 0)
            return Failure("识别异常：输入为空，没有可识别的图片数据。");
        var engine = CreateEngine(preferLang);
        if (engine is null)
            return Failure("识别异常：没有可用的 Windows OCR 引擎。");
        try
        {
            var lines = new List<OcrLineText>();
            using var ms = new MemoryStream(png);
            using var ras = new InMemoryRandomAccessStream();
            using (var outStream = ras.GetOutputStreamAt(0))
            {
                using var dw = new DataWriter(outStream);
                dw.WriteBytes(png);
                await dw.StoreAsync();
                await dw.FlushAsync();
            }
            var decoder = await BitmapDecoder.CreateAsync(ras);
            using var bitmap = await decoder.GetSoftwareBitmapAsync();
            var bitmapDiag = $"bitmap={bitmap.BitmapPixelFormat}/{bitmap.BitmapAlphaMode} {bitmap.PixelWidth}x{bitmap.PixelHeight}";
            var result = await engine.RecognizeAsync(bitmap);
            var successDiag = $"{bitmapDiag}; lines={result.Lines.Count} text='{result.Text}'";
            foreach (var line in result.Lines)
            {
                var words = line.Words;
                if (words.Count == 0) continue;
                float x = (float)words.Min(w => w.BoundingRect.X), y = (float)words.Min(w => w.BoundingRect.Y);
                float r = (float)words.Max(w => w.BoundingRect.X + w.BoundingRect.Width);
                float b = (float)words.Max(w => w.BoundingRect.Y + w.BoundingRect.Height);
                lines.Add(new OcrLineText(line.Text, x, y, r - x, b - y));
            }
            return new OcrEngineResult { Ok = true, Error = null, Diagnostics = successDiag, Lines = lines };
        }
        catch (Exception ex)
        {
            return Failure("识别异常：" + ex.GetType().Name + "：" + ex.Message);
        }
    }

    // ───────── 窗口截图 ─────────

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] private static extern int GetWindowTextLength(IntPtr hWnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int max);

    /// <summary>
    /// 找游戏窗口。游戏常把窗口挂在**另一个同 exe 的进程**上（Godot/Unity 都会），
    /// 这时 <c>Process.MainWindowHandle</c> 是 0，需要自己枚举。
    /// 策略：同 exe 路径的所有进程 → 可见且有标题的顶层窗口 → 取面积最大的。
    /// </summary>
    public static IntPtr FindGameWindow(Process proc, string? titleHint = null)
    {
        try
        {
            proc.Refresh();
            if (proc.MainWindowHandle != IntPtr.Zero) return proc.MainWindowHandle;
        }
        catch { }

        string? exePath = null;
        try { exePath = proc.MainModule?.FileName; } catch { }

        var pids = new HashSet<uint> { (uint)proc.Id };
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id == proc.Id) continue;
                    if (exePath is not null && string.Equals(p.MainModule?.FileName, exePath, StringComparison.OrdinalIgnoreCase))
                        pids.Add((uint)p.Id);
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        catch { }

        var best = IntPtr.Zero;
        long bestArea = 0;
        var byTitle = IntPtr.Zero;
        long byTitleArea = 0;
        try
        {
            EnumWindows((hwnd, _) =>
            {
                try
                {
                    if (!IsWindowVisible(hwnd)) return true;
                    if (GetWindowTextLength(hwnd) == 0) return true;
                    if (!GetWindowRect(hwnd, out var r)) return true;
                    var area = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
                    if (area <= 0) return true;
                    GetWindowThreadProcessId(hwnd, out var pid);
                    if (pids.Contains(pid) && area > bestArea) { bestArea = area; best = hwnd; }
                    if (!string.IsNullOrWhiteSpace(titleHint) && area > byTitleArea)
                    {
                        var buf = new StringBuilder(512);
                        GetWindowText(hwnd, buf, buf.Capacity);
                        var t = buf.ToString();
                        if (t.Contains(titleHint!, StringComparison.OrdinalIgnoreCase)) { byTitleArea = area; byTitle = hwnd; }
                    }
                }
                catch { }
                return true;
            }, IntPtr.Zero);
        }
        catch { }

        if (best != IntPtr.Zero) return best;
        return byTitle;
    }

    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hWnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    /// <summary>
    /// 智能截图：先 PrintWindow（不抢焦点），若画面"均匀得可疑"（D3D/Vulkan 游戏常见）就
    /// 反复重试，仍不行再切前台用 CopyFromScreen 兜底。
    /// 返回 (png, 诊断说明)。
    /// </summary>
    public static (byte[]? png, string note) CaptureWindowSmart(IntPtr hwnd, int tries = 4, int gapMs = 700)
    {
        if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd)) return (null, "窗口不可见");
        var best = (png: (byte[]?)null, score: -1.0, note: "");
        var rect = default(Rect);
        for (var i = 0; i < tries; i++)
        {
            var png = CaptureWindow(hwnd);
            if (png is not null)
            {
                var score = UniformityScore(png);
                if (score > best.score) best = (png, score, $"PrintWindow 第 {i + 1} 次，细节分 {score:0.0}");
                if (score > 40) return (png, $"PrintWindow 第 {i + 1} 次，细节分 {score:0.0}");
            }
            Thread.Sleep(gapMs);
        }

        // 兜底：切前台 + 截屏区域
        try
        {
            if (GetWindowRect(hwnd, out rect))
            {
                SetForegroundWindow(hwnd);
                Thread.Sleep(400);
                var w = rect.Right - rect.Left;
                var h = rect.Bottom - rect.Top;
                if (w > 0 && h > 0 && w <= 10000 && h <= 10000)
                {
                    using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(bmp))
                        g.CopyFromScreen(rect.Left, rect.Top, 0, 0, new Size(w, h));
                    using var ms = new MemoryStream();
                    bmp.Save(ms, ImageFormat.Png);
                    var screenPng = ms.ToArray();
                    var screenScore = UniformityScore(screenPng);
                    if (screenScore > best.score)
                        best = (screenPng, screenScore, $"CopyFromScreen（前台），细节分 {screenScore:0.0}");
                }
            }
        }
        catch { }

        if (best.png is null) return (null, "截图失败");
        return (best.png, best.note + (best.score <= 40 ? "（画面偏暗/均匀，可能是加载中或 D3D 截屏受限）" : ""));
    }

    /// <summary>画面"细节分"：0=纯色，越大越可能有文字。用灰度梯度均值衡量。</summary>
    public static double UniformityScore(byte[] png)
    {
        try
        {
            using var ms = new MemoryStream(png);
            using var bmp = new Bitmap(ms);
            var w = bmp.Width;
            var h = bmp.Height;
            if (w < 8 || h < 8) return 0;
            var stepX = Math.Max(1, w / 160);
            var stepY = Math.Max(1, h / 90);
            double sum = 0;
            var n = 0;
            for (var y = stepY; y < h; y += stepY)
            {
                for (var x = stepX; x < w; x += stepX)
                {
                    var a = bmp.GetPixel(x, y);
                    var b = bmp.GetPixel(x - stepX, y - stepY);
                    sum += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
                    n++;
                }
            }
            return n == 0 ? 0 : sum / n;
        }
        catch { return 0; }
    }

    /// <summary>窗口矩形（屏幕坐标，公开给命令行用来换算点击位置）。</summary>
    public struct NativeRect { public int Left, Top, Right, Bottom; }

    public static bool TryGetWindowRect(IntPtr hwnd, out NativeRect rect)
    {
        rect = default;
        if (!GetWindowRect(hwnd, out var r)) return false;
        rect = new NativeRect { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };
        return true;
    }

    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hWnd, ref POINT pt);
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, IntPtr extra);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);

    /// <summary>把窗口切到前台并在屏幕坐标 (x,y) 点一下。</summary>
    public static void ClickAt(IntPtr hwnd, int screenX, int screenY)
    {
        try
        {
            SetForegroundWindow(hwnd);
            Thread.Sleep(300);
            SetCursorPos(screenX, screenY);
            Thread.Sleep(150);
            mouse_event(0x0002, 0, 0, 0, IntPtr.Zero);   // LEFT DOWN
            Thread.Sleep(80);
            mouse_event(0x0004, 0, 0, 0, IntPtr.Zero);   // LEFT UP
        }
        catch { }
    }

    /// <summary>截一个窗口的图像（PrintWindow，后台窗口也能截到，不会抢焦点）。</summary>
    public static byte[]? CaptureWindow(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsWindowVisible(hwnd)) return null;
        if (!GetWindowRect(hwnd, out var rect)) return null;
        var w = rect.Right - rect.Left;
        var h = rect.Bottom - rect.Top;
        if (w <= 0 || h <= 0 || w > 10000 || h > 10000) return null;
        try
        {
            using var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                var hdc = g.GetHdc();
                try
                {
                    // 2 = PW_RENDERFULLCONTENT（Win8.1+，能截到 DirectX/WebGL 内容）
                    if (!PrintWindow(hwnd, hdc, 2)) PrintWindow(hwnd, hdc, 0);
                }
                finally { g.ReleaseHdc(hdc); }
            }
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }
        catch { return null; }
    }
}

/// <summary>一行 OCR 文本及其在画面上的位置（Left/Top/Width/Height，像素）。</summary>
public sealed record OcrLineText(string Text, float Left, float Top, float Width, float Height);

/// <summary>
/// F-11：单次 Windows OCR 识别的结构化结果。失败时 <see cref="Ok"/>=false、<see cref="Error"/> 为本次失败原因；
/// 成功时 <see cref="Diagnostics"/> 保存本次诊断（位图格式/行数等）。只属于本次调用，可安全跨线程传递。
/// </summary>
public sealed class OcrEngineResult
{
    public bool Ok { get; init; }
    public string? Error { get; init; }
    public string Diagnostics { get; init; } = "";
    public IReadOnlyList<OcrLineText> Lines { get; init; } = Array.Empty<OcrLineText>();
}
