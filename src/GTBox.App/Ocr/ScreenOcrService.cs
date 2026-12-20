using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Windows.Globalization;
using Windows.Media.Ocr;

namespace GTBox.App.Ocr;

/// <summary>
/// H1-M2：屏幕取词 OCR 后端（截图 → 显式语言 OCR → 归一化 → 翻译编排）。
///
/// 设计约束：
/// 1. 只读屏幕像素，不附着／不写入其它进程；截图只留在内存（PNG 字节），本服务不落盘、不记录图片内容。
/// 2. 语言必须显式传入（ja-JP/ja、en-US/en、zh-CN/zh-Hans-CN）；映射由 <see cref="ResolveLanguage"/> 精确匹配
///    <see cref="OcrService.AvailableLanguages"/>，缺包／不支持的标签返回明确错误，绝不静默回退到其它语言。
/// 3. 识别复用 <see cref="OcrService.RecognizePngAsync"/>（Windows.Media.Ocr），本服务补充：输入校验、超时／取消、
///    显式语言前置校验、行级归一化（<see cref="OcrTextNormalizer"/>）与统一结果模型。
/// 4. 翻译不复制任何 provider/预算/术语/缓存逻辑：通过翻译委托注入。可直接传
///    <c>vm.TranslateClipboardTextAsync</c>（M1 的预算、术语、控制码、共享缓存、usage 入账全部保留），
///    也可传任意 <c>Func&lt;string, CancellationToken, Task&lt;string&gt;&gt;</c> 供测试或其它实现。
/// 5. 所有公开方法不抛常规异常：失败以 Ok=false + ErrorCode + 中文 Error 返回。带翻译委托的方法应在 UI 线程调用，
///    翻译委托在捕获的同步上下文上被调用（与 M1 VM 方法的 UI 快照约定一致）。
/// </summary>
public static class ScreenOcrService
{
    /// <summary>默认识别超时（毫秒）。</summary>
    public const int DefaultTimeoutMs = 10_000;
    /// <summary>默认超时。支持 TimeSpan.Zero（立即超时，便于确定性测试）与 Timeout.InfiniteTimeSpan（不设超时）。</summary>
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMilliseconds(DefaultTimeoutMs);

    /// <summary>单次截图允许的最大边长（物理像素）。</summary>
    public const int MaxCaptureDimension = 10000;
    /// <summary>单次截图允许的最大像素数（约 4000 万，4K/5K 屏幕及常见多屏区域足够，避免误选整张超大虚拟桌面导致 OOM）。</summary>
    public const long MaxCapturePixels = 40_000_000;

    // ───────── 显式语言映射 ─────────

    // 注意：这里只列明确支持的标签；未知标签（如 zh-TW、ko、fr-FR）一律拒绝，不做语言猜测或回退。
    private static readonly (string[] Requests, string[] WindowsTags)[] LanguageMap =
    {
        (new[] { "ja", "ja-JP" }, new[] { "ja-JP", "ja" }),
        (new[] { "en", "en-US" }, new[] { "en-US", "en" }),
        (new[] { "zh-CN", "zh-Hans-CN", "zh-Hans" }, new[] { "zh-Hans-CN", "zh-CN" }),
    };

    /// <summary>应用层允许显式请求的语言标签（含常见别名）。</summary>
    public static IReadOnlyList<string> SupportedRequestLanguages { get; } =
        Array.AsReadOnly(LanguageMap.SelectMany(m => m.Requests).ToArray());

    /// <summary>本机可用的 Windows OCR 语言快照（委托 <see cref="OcrService.AvailableLanguages"/>）。</summary>
    public static IReadOnlyList<string> AvailableWindowsLanguages() => OcrService.AvailableLanguages();

    /// <summary>
    /// 显式语言解析：请求标签 → 本机实际可用的 Windows OCR 标签。
    /// 例：<c>ja-JP</c> → 若本机可用标签为 <c>ja-JP</c> 则用之，否则查 <c>ja</c>；<c>zh-CN</c> → <c>zh-Hans-CN</c>。
    /// 不命中时 <see cref="OcrLanguageResolution.Ok"/>=false，并区分“不支持的语言”与“本机语言包缺失”。
    /// </summary>
    public static OcrLanguageResolution ResolveLanguage(string? lang) => ResolveLanguage(lang, OcrService.AvailableLanguages());

    /// <summary>
    /// 可传入显式语言包快照的重载（便于 UI 预览／隔离测试）：只按给定 <paramref name="available"/> 解析，从不读取其它引擎。
    /// </summary>
    public static OcrLanguageResolution ResolveLanguage(string? lang, IReadOnlyList<string>? available)
    {
        var requested = (lang ?? "").Trim();
        var avail = (available ?? Array.Empty<string>()).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        var supported = SupportedRequestLanguages;
        var supportedText = string.Join("、", LanguageMap.Select(m => $"{m.Requests[0]}({string.Join("/", m.Requests.Skip(1))})"));

        OcrLanguageResolution KnownFailure(string error, string[]? candidates = null) => new()
        {
            Ok = false, Known = candidates is not null, RequestedLanguage = requested, WindowsTag = null, Error = error,
            SupportedRequestLanguages = supported, CandidateTags = candidates ?? Array.Empty<string>(), AvailableTags = avail,
        };

        if (requested.Length == 0)
            return KnownFailure($"未指定 OCR 语言；请显式选择：{supportedText}。不会猜测或回退到其它语言。");

        var entry = LanguageMap.FirstOrDefault(m =>
            m.Requests.Any(r => string.Equals(r, requested, StringComparison.OrdinalIgnoreCase)));
        if (entry.Requests is null)
            return KnownFailure($"不支持的语言标签「{requested}」；仅支持：{supportedText}。不会猜测或回退到其它语言。");

        var candidates = entry.WindowsTags;
        var actual = avail.FirstOrDefault(a => candidates.Any(c => string.Equals(a, c, StringComparison.OrdinalIgnoreCase)));
        if (actual is null)
        {
            var availText = avail.Count == 0 ? "（无）" : string.Join("、", avail);
            return KnownFailure(
                $"本机没有可用的「{requested}」OCR 语言包／识别引擎（尝试标签：{string.Join("、", candidates)}）。本机已安装：{availText}。不会回退到其它语言，请安装对应语言包或显式选择其它语言。",
                candidates);
        }

        return new OcrLanguageResolution
        {
            Ok = true, Known = true, RequestedLanguage = requested, WindowsTag = actual, Error = "",
            SupportedRequestLanguages = supported, CandidateTags = candidates, AvailableTags = avail,
        };
    }

    // ───────── 屏幕截图（物理像素） ─────────

    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int nIndex);
    private const int SmCxScreen = 0, SmCyScreen = 1;
    private const int SmXVirtualScreen = 76, SmYVirtualScreen = 77, SmCxVirtualScreen = 78, SmCyVirtualScreen = 79;

    /// <summary>主显示器物理像素矩形（左上角 0,0）。</summary>
    public static PixelRect GetPrimaryScreenBounds()
    {
        try
        {
            var w = GetSystemMetrics(SmCxScreen);
            var h = GetSystemMetrics(SmCyScreen);
            return w > 0 && h > 0 ? new PixelRect(0, 0, w, h) : default;
        }
        catch { return default; }
    }

    /// <summary>
    /// 整个虚拟桌面（所有显示器）的物理像素包围盒；多屏时 X/Y 可为负。
    /// 框选 UI 用它约束选区；主屏全屏可直接用 <see cref="GetPrimaryScreenBounds"/>。
    /// </summary>
    public static PixelRect GetVirtualScreenBounds()
    {
        try
        {
            var x = GetSystemMetrics(SmXVirtualScreen);
            var y = GetSystemMetrics(SmYVirtualScreen);
            var w = GetSystemMetrics(SmCxVirtualScreen);
            var h = GetSystemMetrics(SmCyVirtualScreen);
            if (w > 0 && h > 0) return new PixelRect(x, y, w, h);
            return GetPrimaryScreenBounds();
        }
        catch { return default; }
    }

    /// <summary>截图主屏全屏（物理像素），返回内存 PNG。</summary>
    public static Task<ScreenCaptureResult> CapturePrimaryScreenAsync(CancellationToken ct = default)
        => CaptureScreenRegionAsync(GetPrimaryScreenBounds(), ct);

    /// <summary>截图整个虚拟桌面（多屏尽力，物理像素），返回内存 PNG。</summary>
    public static Task<ScreenCaptureResult> CaptureVirtualScreenAsync(CancellationToken ct = default)
        => CaptureScreenRegionAsync(GetVirtualScreenBounds(), ct);

    /// <summary>异步入参：截取屏幕指定物理像素区域并编码为 PNG 字节（在后台线程调用 GDI CopyFromScreen）。</summary>
    public static Task<ScreenCaptureResult> CaptureScreenRegionAsync(PixelRect rect, CancellationToken ct = default)
        => Task.Run(() => CaptureScreenRegionCore(rect, ct), CancellationToken.None);

    /// <summary>同步版区域截图；UI 线程请使用 <see cref="CaptureScreenRegionAsync"/> 或放到后台线程。</summary>
    public static ScreenCaptureResult CaptureScreenRegion(PixelRect rect, CancellationToken ct = default)
        => CaptureScreenRegionCore(rect, ct);

    private static ScreenCaptureResult CaptureScreenRegionCore(PixelRect rect, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        ScreenCaptureResult Fail(OcrErrorCode code, string error, PixelRect region = default) => new()
        {
            Ok = false, ErrorCode = code, Error = error, Png = null, Region = region, ElapsedMs = sw.ElapsedMilliseconds,
        };

        if (ct.IsCancellationRequested) return Fail(OcrErrorCode.Canceled, "已取消截图。");
        if (rect.IsEmpty) return Fail(OcrErrorCode.InvalidArgument, $"截图区域无效：宽高必须为正（收到 {rect.Width}×{rect.Height}）。", rect);
        if (rect.Width > MaxCaptureDimension || rect.Height > MaxCaptureDimension)
            return Fail(OcrErrorCode.InvalidArgument, $"截图区域过大（{rect.Width}×{rect.Height}），单边不得超过 {MaxCaptureDimension} 像素。", rect);
        if ((long)rect.Width * rect.Height > MaxCapturePixels)
            return Fail(OcrErrorCode.InvalidArgument, $"截图区域过大（{rect.Width}×{rect.Height}），最多 {MaxCapturePixels:N0} 像素。", rect);

        // 约束到虚拟桌面范围（多屏可为负坐标），避免 CopyFromScreen 在桌面外抛异常或截到黑边。
        var actual = rect;
        var virtualBounds = GetVirtualScreenBounds();
        if (!virtualBounds.IsEmpty)
        {
            var left = Math.Max(rect.X, virtualBounds.X);
            var top = Math.Max(rect.Y, virtualBounds.Y);
            var right = Math.Min(rect.Right, virtualBounds.Right);
            var bottom = Math.Min(rect.Bottom, virtualBounds.Bottom);
            if (right <= left || bottom <= top)
                return Fail(OcrErrorCode.InvalidArgument,
                    $"截图区域 ({rect.X},{rect.Y},{rect.Width},{rect.Height}) 超出当前虚拟桌面 ({virtualBounds.X},{virtualBounds.Y},{virtualBounds.Width},{virtualBounds.Height})。", rect);
            actual = new PixelRect(left, top, right - left, bottom - top);
        }

        try
        {
            using var bmp = new Bitmap(actual.Width, actual.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(actual.X, actual.Y, 0, 0, new Size(actual.Width, actual.Height), CopyPixelOperation.SourceCopy);
            }
            if (ct.IsCancellationRequested) return Fail(OcrErrorCode.Canceled, "已取消截图。", actual);
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            var png = ms.ToArray();
            if (png.Length == 0) return Fail(OcrErrorCode.CaptureFailed, "屏幕截图失败：编码 PNG 结果为空。", actual);
            sw.Stop();
            return new ScreenCaptureResult
            {
                Ok = true, ErrorCode = OcrErrorCode.None, Error = "", Png = png, Region = actual,
                ImageWidth = actual.Width, ImageHeight = actual.Height, ElapsedMs = sw.ElapsedMilliseconds,
            };
        }
        catch (Exception ex)
        {
            return Fail(OcrErrorCode.CaptureFailed,
                $"屏幕截图失败（可能没有可用的交互式桌面／被安全桌面遮挡）：{ex.GetType().Name}：{ex.Message}", actual);
        }
    }

    // ───────── OCR 识别 ─────────

    /// <summary>
    /// 对内存 PNG 显式语言 OCR（默认 10 秒超时）。
    /// 空图／纯色图：Ok=true、IsEmpty=true、Lines 为空；语言不支持／缺包、坏图、超时、取消均为 Ok=false 并带明确 ErrorCode。
    /// </summary>
    public static Task<OcrRecognitionResult> RecognizePngAsync(byte[] png, string lang, CancellationToken ct = default)
        => RecognizePngAsync(png, lang, null, ct);

    /// <inheritdoc cref="RecognizePngAsync(byte[], string, CancellationToken)"/>
    /// <param name="timeout">识别超时；null=默认 10 秒；TimeSpan.Zero=立即超时；Timeout.InfiniteTimeSpan=不超时。</param>
    public static async Task<OcrRecognitionResult> RecognizePngAsync(byte[] png, string lang, TimeSpan? timeout, CancellationToken ct = default)
    {
        var totalSw = Stopwatch.StartNew();
        return await RecognizePngCoreAsync(png, lang, timeout, ct, null, 0, totalSw).ConfigureAwait(false);
    }

    /// <summary>
    /// 截取屏幕指定物理像素区域 → 显式语言 OCR → 归一化（默认 10 秒识别超时）。
    /// 先校验语言再截图：语言不可用时不申请截图。返回的 Region 为实际截取区域（必要时已裁剪到虚拟桌面内）。
    /// </summary>
    public static Task<OcrRecognitionResult> RecognizeRegionAsync(PixelRect rect, string lang, CancellationToken ct = default)
        => RecognizeRegionAsync(rect, lang, null, ct);

    /// <inheritdoc cref="RecognizeRegionAsync(PixelRect, string, CancellationToken)"/>
    public static async Task<OcrRecognitionResult> RecognizeRegionAsync(PixelRect rect, string lang, TimeSpan? timeout, CancellationToken ct = default)
    {
        var totalSw = Stopwatch.StartNew();
        var requested = (lang ?? "").Trim();

        OcrRecognitionResult Fail(OcrErrorCode code, string error, PixelRect? region) => new()
        {
            Ok = false, ErrorCode = code, Error = error, RequestedLanguage = requested, UsedLanguage = null,
            Region = region, ElapsedMs = totalSw.ElapsedMilliseconds,
            ImageWidth = region is { IsEmpty: false } r ? r.Width : 0,
            ImageHeight = region is { IsEmpty: false } r2 ? r2.Height : 0,
        };

        if (ct.IsCancellationRequested) return Fail(OcrErrorCode.Canceled, "已取消 OCR 识别。", rect);

        // 显式语言前置校验：在截屏之前就拒绝不支持／缺失的语言，避免无意义截图，也避免任何回退。
        var resolution = ResolveLanguage(lang);
        if (!resolution.Ok)
        {
            var code = resolution.Known ? OcrErrorCode.LanguageUnavailable : OcrErrorCode.LanguageUnsupported;
            return Fail(code, resolution.Error, rect);
        }

        var capture = await CaptureScreenRegionAsync(rect, ct).ConfigureAwait(false);
        if (!capture.Ok || capture.Png is null || capture.Png.Length == 0)
        {
            var code = capture.ErrorCode == OcrErrorCode.None ? OcrErrorCode.CaptureFailed : capture.ErrorCode;
            var fail = Fail(code, string.IsNullOrWhiteSpace(capture.Error) ? "屏幕截图失败：没有获得 PNG 数据。" : capture.Error,
                capture.Region.IsEmpty ? rect : capture.Region);
            return new OcrRecognitionResult
            {
                Ok = false, ErrorCode = fail.ErrorCode, Error = fail.Error, RequestedLanguage = requested, UsedLanguage = null,
                Region = capture.Region.IsEmpty ? rect : capture.Region, ImageWidth = capture.ImageWidth, ImageHeight = capture.ImageHeight,
                ElapsedMs = totalSw.ElapsedMilliseconds, CaptureElapsedMs = capture.ElapsedMs, RecognitionElapsedMs = 0,
            };
        }

        return await RecognizePngCoreAsync(capture.Png, lang, timeout, ct, capture.Region, capture.ElapsedMs, totalSw).ConfigureAwait(false);
    }

    private static bool TryValidateImage(byte[] png, out int width, out int height, out string error)
    {
        width = 0; height = 0; error = "";
        // System.Drawing 对“截掉后半段的 PNG”可能仍能解出头与尺寸；PNG 输入先走块结构校验，明确拒绝截断/缺 IEND。
        if (!TryValidatePngStructure(png, out error)) return false;
        try
        {
            using var ms = new MemoryStream(png, writable: false);
            using var img = Image.FromStream(ms, useEmbeddedColorManagement: false, validateImageData: true);
            width = img.Width; height = img.Height;
            if (width <= 0 || height <= 0)
            {
                error = $"解码后的图片尺寸无效：{width}×{height}。";
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            error = $"{ex.GetType().Name}：{ex.Message}";
            return false;
        }
    }

    private static bool HasPngSignature(byte[] d)
        => d.Length >= 8 && d[0] == 0x89 && d[1] == 0x50 && d[2] == 0x4E && d[3] == 0x47
           && d[4] == 0x0D && d[5] == 0x0A && d[6] == 0x1A && d[7] == 0x0A;

    /// <summary>PNG 结构快速校验：逐块检查长度不越界、必须有 IHDR/IDAT/IEND。非 PNG 签名交给后续解码器判定（兼容 JPG）。</summary>
    private static bool TryValidatePngStructure(byte[] d, out string error)
    {
        error = "";
        if (!HasPngSignature(d)) return true;
        var pos = 8;
        bool seenIhdr = false, seenIdat = false, seenIend = false;
        while (pos + 12 <= d.Length)
        {
            long len = ((long)d[pos] << 24) | ((long)d[pos + 1] << 16) | ((long)d[pos + 2] << 8) | d[pos + 3];
            var type = Encoding.ASCII.GetString(d, pos + 4, 4);
            if (len < 0 || len > int.MaxValue || (long)pos + 12 + len > d.Length)
            {
                error = $"PNG 数据不完整（{type} 块被截断）。";
                return false;
            }
            if (type == "IHDR") seenIhdr = true;
            else if (type == "IDAT") seenIdat = true;
            else if (type == "IEND") { seenIend = true; break; }
            pos += 12 + (int)len;
        }
        if (!seenIend) { error = "PNG 数据不完整（缺少 IEND 结束块，可能被截断）。"; return false; }
        if (!seenIhdr) { error = "PNG 数据无效（缺少 IHDR 头块）。"; return false; }
        if (!seenIdat) { error = "PNG 数据无效（缺少 IDAT 数据块）。"; return false; }
        return true;
    }

    private static async Task<OcrRecognitionResult> RecognizePngCoreAsync(byte[]? png, string? lang, TimeSpan? timeout,
        CancellationToken ct, PixelRect? region, long captureMs, Stopwatch totalSw)
    {
        var requested = (lang ?? "").Trim();
        var ocrSw = new Stopwatch();

        OcrRecognitionResult Fail(OcrErrorCode code, string error, string? usedTag = null, int w = 0, int h = 0, long captureElapsed = -1) => new()
        {
            Ok = false, ErrorCode = code, Error = error, IsEmpty = false, RequestedLanguage = requested, UsedLanguage = usedTag,
            RawText = "", NormalizedText = "", Lines = Array.Empty<OcrTextLine>(), Region = region,
            ImageWidth = w, ImageHeight = h, CaptureElapsedMs = captureElapsed >= 0 ? captureElapsed : captureMs,
            RecognitionElapsedMs = ocrSw.IsRunning ? ocrSw.ElapsedMilliseconds : (ocrSw.ElapsedMilliseconds > 0 ? ocrSw.ElapsedMilliseconds : 0),
            ElapsedMs = totalSw.ElapsedMilliseconds,
        };

        if (ct.IsCancellationRequested) return Fail(OcrErrorCode.Canceled, "已取消 OCR 识别。");
        if (png is null || png.Length == 0) return Fail(OcrErrorCode.InvalidImage, "OCR 输入为空：没有可识别的 PNG 图片。");

        var resolution = ResolveLanguage(lang);
        if (!resolution.Ok)
        {
            var code = resolution.Known ? OcrErrorCode.LanguageUnavailable : OcrErrorCode.LanguageUnsupported;
            return Fail(code, resolution.Error);
        }
        var windowsTag = resolution.WindowsTag!;

        if (!TryValidateImage(png, out var imgW, out var imgH, out var imgErr))
            return Fail(OcrErrorCode.InvalidImage, $"图片数据无效或已损坏，无法解码为 PNG：{imgErr}");

        var maxDim = DefaultMaxImageDimension();
        if (imgW > maxDim || imgH > maxDim)
            return Fail(OcrErrorCode.ImageTooLarge, $"图片尺寸 {imgW}×{imgH} 超过 Windows OCR 上限（单边最多 {maxDim} 像素）；请缩小选区或裁切后重试。", windowsTag, imgW, imgH);

        // 超时参数：null=默认 10s；Infinite=-1ms 不超时；<=0 立即超时。
        var effective = timeout ?? DefaultTimeout;
        var infinite = effective == Timeout.InfiniteTimeSpan;
        if (!infinite && effective <= TimeSpan.Zero)
            return Fail(OcrErrorCode.Timeout, "OCR 识别超时（超时时间为 0）。", windowsTag, imgW, imgH);

        // 用实际命中的 Windows 标签精确创建一次引擎做前置校验；若失败返回语言不可用，绝不交给回退逻辑。
        try
        {
            var exact = OcrEngine.TryCreateFromLanguage(new Language(windowsTag));
            if (exact is null)
                return Fail(OcrErrorCode.LanguageUnavailable,
                    $"无法为「{windowsTag}」创建 Windows OCR 引擎（语言包不可用）；不会回退到其它语言。", null, imgW, imgH);
        }
        catch (Exception ex)
        {
            return Fail(OcrErrorCode.LanguageUnavailable,
                $"无法为「{windowsTag}」创建 Windows OCR 引擎：{ex.GetType().Name}：{ex.Message}；不会回退到其它语言。", null, imgW, imgH);
        }

        IReadOnlyList<OcrLineText> lines;
        ocrSw.Restart();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (!infinite)
        {
            // CancelAfter 接受不超过 int.MaxValue 毫秒（约 24.8 天）。
            var maxMs = int.MaxValue - 1;
            var ms = effective.TotalMilliseconds >= maxMs ? maxMs : Math.Max(1, (long)Math.Ceiling(effective.TotalMilliseconds));
            linked.CancelAfter((int)ms);
        }
        Task<OcrEngineResult>? recognizeTask = null;
        try
        {
            // F-11：使用单次调用隔离的结构化结果（不读共享静态 OcrService.LastError），避免并发/迟到任务误判。
            // 放到线程池启动，避免 WinRT 同步阶段阻塞调用线程；用 WaitAsync 实现取消／超时。
            recognizeTask = Task.Run(() => OcrService.RecognizePngDetailedAsync(png, windowsTag));
            var outcome = await recognizeTask.WaitAsync(linked.Token).ConfigureAwait(false);
            ocrSw.Stop();
            if (!outcome.Ok)
                return Fail(OcrErrorCode.EngineFailure, $"OCR 引擎识别失败：{outcome.Error ?? "未知错误"}", windowsTag, imgW, imgH);
            lines = outcome.Lines;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            ObserveBackgroundFault(recognizeTask);
            ocrSw.Stop();
            return Fail(OcrErrorCode.Canceled, "已取消 OCR 识别。", windowsTag, imgW, imgH);
        }
        catch (OperationCanceledException)
        {
            ObserveBackgroundFault(recognizeTask);
            ocrSw.Stop();
            return Fail(OcrErrorCode.Timeout,
                $"OCR 识别超时（超过 {effective.TotalMilliseconds:0} 毫秒），已放弃等待。可缩小选区或重试。", windowsTag, imgW, imgH);
        }
        catch (TimeoutException)
        {
            ObserveBackgroundFault(recognizeTask);
            ocrSw.Stop();
            return Fail(OcrErrorCode.Timeout,
                $"OCR 识别超时（超过 {effective.TotalMilliseconds:0} 毫秒），已放弃等待。可缩小选区或重试。", windowsTag, imgW, imgH);
        }
        catch (Exception ex)
        {
            ObserveBackgroundFault(recognizeTask);
            ocrSw.Stop();
            return Fail(OcrErrorCode.EngineFailure, $"OCR 识别异常：{ex.GetType().Name}：{ex.Message}", windowsTag, imgW, imgH);
        }

        var rawTexts = new List<string>();
        var normTexts = new List<string>();
        var built = new List<OcrTextLine>();
        foreach (var line in lines)
        {
            if (line is null) continue;
            var raw = (line.Text ?? "").Trim();
            if (raw.Length == 0) continue;
            var norm = OcrTextNormalizer.NormalizeLine(raw);
            rawTexts.Add(raw);
            if (norm.Length == 0) continue;
            normTexts.Add(norm);
            built.Add(new OcrTextLine(raw, norm, line.Left, line.Top, line.Width, line.Height));
        }

        var rawJoined = string.Join("\n", rawTexts);
        var normJoined = string.Join("\n", normTexts);
        return new OcrRecognitionResult
        {
            Ok = true, ErrorCode = OcrErrorCode.None, Error = "", IsEmpty = normJoined.Length == 0,
            RequestedLanguage = requested, UsedLanguage = windowsTag, RawText = rawJoined, NormalizedText = normJoined,
            Lines = built, ElapsedMs = totalSw.ElapsedMilliseconds, CaptureElapsedMs = captureMs,
            RecognitionElapsedMs = ocrSw.ElapsedMilliseconds, ImageWidth = imgW, ImageHeight = imgH, Region = region,
        };
    }

    /// <summary>
    /// F-11：超时/取消只放弃等待，底层 WinRT 识别无法被真正中断；注册仅故障延续观察迟到异常，
    /// 避免任务稍后失败时产生 UnobservedTaskException（结果本身已被丢弃，不写任何共享状态）。
    /// </summary>
    private static void ObserveBackgroundFault(Task? task)
    {
        if (task is null) return;
        if (task.IsCompleted)
        {
            _ = task.Exception; // 已完成（含已失败）：读取 Exception 以标记已观察。
            return;
        }
        _ = task.ContinueWith(static t => _ = t.Exception, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    private static int DefaultMaxImageDimension()
    {
        try
        {
            var d = OcrEngine.MaxImageDimension;
            return d > 0 && d <= int.MaxValue ? (int)d : 10000;
        }
        catch { return 10000; }
    }

    // ───────── OCR → 归一化 → 翻译编排 ─────────

    /// <summary>
    /// 内存 PNG → 显式语言 OCR → 归一化 → 注入的字符串翻译委托。
    /// 委托收到的是归一化全文（多行以 '\n' 连接），不会收到带 CJK 插入空格的原始文本。
    /// </summary>
    public static async Task<OcrTranslateResult> RecognizeAndTranslateAsync(byte[] png, string lang,
        Func<string, CancellationToken, Task<string>> translate, CancellationToken ct = default)
    {
        var totalSw = Stopwatch.StartNew();
        if (translate is null)
            return OcrTranslateResultFactory.InvalidArgument(lang, "翻译委托为空。", totalSw);
        var rec = await RecognizePngAsync(png, lang, ct);
        return await TranslateRecognizedAsync(rec, translate, ct);
    }

    /// <summary>
    /// 内存 PNG → 显式语言 OCR → 归一化 → 真实 M1 剪贴板翻译委托（如 <c>vm.TranslateClipboardTextAsync</c>）。
    /// 一行调用：<c>var r = await ScreenOcrService.RecognizeAndTranslateAsync(png, "ja-JP", vm.TranslateClipboardTextAsync, ct);</c>
    /// 复用 VM 的语言/术语/控制码/缓存/预算/usage 路径，不新增任何绕过逻辑。应在 UI 线程调用（委托在捕获上下文执行）。
    /// </summary>
    public static async Task<OcrTranslateResult> RecognizeAndTranslateAsync(byte[] png, string lang,
        Func<string, CancellationToken, Task<ClipboardTranslateResult>> translate, CancellationToken ct = default)
    {
        var totalSw = Stopwatch.StartNew();
        if (translate is null)
            return OcrTranslateResultFactory.InvalidArgument(lang, "翻译委托为空。", totalSw);
        var rec = await RecognizePngAsync(png, lang, ct);
        return await TranslateRecognizedAsync(rec, translate, ct);
    }

    /// <summary>截取屏幕物理像素区域 → OCR → 归一化 → 注入的字符串翻译委托。</summary>
    public static async Task<OcrTranslateResult> RecognizeRegionAndTranslateAsync(PixelRect rect, string lang,
        Func<string, CancellationToken, Task<string>> translate, CancellationToken ct = default)
    {
        var totalSw = Stopwatch.StartNew();
        if (translate is null)
            return OcrTranslateResultFactory.InvalidArgument(lang, "翻译委托为空。", totalSw);
        var rec = await RecognizeRegionAsync(rect, lang, ct);
        return await TranslateRecognizedAsync(rec, translate, ct);
    }

    /// <summary>
    /// 屏幕区域 → OCR → 归一化 → 真实 M1 剪贴板翻译委托（如 <c>vm.TranslateClipboardTextAsync</c>）。
    /// 一行调用：<c>var r = await ScreenOcrService.RecognizeRegionAndTranslateAsync(rect, "ja-JP", vm.TranslateClipboardTextAsync, ct);</c>
    /// </summary>
    public static async Task<OcrTranslateResult> RecognizeRegionAndTranslateAsync(PixelRect rect, string lang,
        Func<string, CancellationToken, Task<ClipboardTranslateResult>> translate, CancellationToken ct = default)
    {
        var totalSw = Stopwatch.StartNew();
        if (translate is null)
            return OcrTranslateResultFactory.InvalidArgument(lang, "翻译委托为空。", totalSw);
        var rec = await RecognizeRegionAsync(rect, lang, ct);
        return await TranslateRecognizedAsync(rec, translate, ct);
    }

    /// <summary>
    /// 对已有识别结果（或用户修正后的归一化文本）按统一契约翻译；注入字符串翻译委托。
    /// 无文字（IsEmpty）不会调用委托，直接返回 ErrorCode.NoText。
    /// </summary>
    public static async Task<OcrTranslateResult> TranslateRecognizedAsync(OcrRecognitionResult? recognition,
        Func<string, CancellationToken, Task<string>> translate, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        // F-12：两个空值分别校验，直接给出确定的 InvalidArgument 与可读原因。
        if (recognition is null)
            return OcrTranslateResultFactory.FromRecognition(null, OcrErrorCode.InvalidArgument, "识别结果为空。", sw);
        if (translate is null)
            return OcrTranslateResultFactory.FromRecognition(recognition, OcrErrorCode.InvalidArgument, "翻译委托为空。", sw);
        var pre = OcrTranslateResultFactory.Precheck(recognition, ct);
        if (pre is not null) return pre;

        var gateSw = Stopwatch.StartNew();
        string? translated;
        try
        {
            // 故意不 ConfigureAwait(false)：在调用方（通常 UI 线程）的同步上下文上调用委托。
            translated = await translate(recognition.NormalizedText, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            gateSw.Stop();
            return OcrTranslateResultFactory.FromRecognition(recognition, OcrErrorCode.Canceled, "已取消翻译。", sw, gateSw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            gateSw.Stop();
            return OcrTranslateResultFactory.FromRecognition(recognition, OcrErrorCode.TranslationFailed,
                $"翻译调用失败：{ex.GetType().Name}：{ex.Message}", sw, gateSw.ElapsedMilliseconds);
        }
        gateSw.Stop();
        if (string.IsNullOrWhiteSpace(translated))
            return OcrTranslateResultFactory.FromRecognition(recognition, OcrErrorCode.TranslationFailed,
                "翻译服务没有返回可用译文，请稍后重试或更换模型。", sw, gateSw.ElapsedMilliseconds);

        return OcrTranslateResultFactory.Success(recognition, translated!, sw, gateSw.ElapsedMilliseconds);
    }

    /// <summary>
    /// 对已有识别结果按统一契约翻译；直接复用 M1 <c>MainViewModel.TranslateClipboardTextAsync</c> 返回的
    /// <see cref="ClipboardTranslateResult"/>，把 CacheHit / tokens / ProviderName / 预算拒绝等原样带出。
    /// </summary>
    public static async Task<OcrTranslateResult> TranslateRecognizedAsync(OcrRecognitionResult? recognition,
        Func<string, CancellationToken, Task<ClipboardTranslateResult>> translate, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        if (recognition is null)
            return OcrTranslateResultFactory.FromRecognition(null, OcrErrorCode.InvalidArgument, "识别结果为空。", sw);
        if (translate is null)
            return OcrTranslateResultFactory.FromRecognition(recognition, OcrErrorCode.InvalidArgument, "翻译委托为空。", sw);
        var pre = OcrTranslateResultFactory.Precheck(recognition, ct);
        if (pre is not null) return pre;

        var gateSw = Stopwatch.StartNew();
        ClipboardTranslateResult? r;
        try
        {
            // 保留同步上下文，让 VM 方法在其约定的 UI 线程上快照 Settings/SelectedGame。
            r = await translate(recognition.NormalizedText, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            gateSw.Stop();
            return OcrTranslateResultFactory.FromRecognition(recognition, OcrErrorCode.Canceled, "已取消翻译。", sw, gateSw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            gateSw.Stop();
            return OcrTranslateResultFactory.FromRecognition(recognition, OcrErrorCode.TranslationFailed,
                $"翻译调用失败：{ex.GetType().Name}：{ex.Message}", sw, gateSw.ElapsedMilliseconds);
        }
        gateSw.Stop();
        var elapsed = r is not null && r.ElapsedMs > 0 ? r.ElapsedMs : gateSw.ElapsedMilliseconds;

        if (r is null)
            return OcrTranslateResultFactory.FromRecognition(recognition, OcrErrorCode.TranslationFailed, "翻译服务没有返回结果。", sw, elapsed);

        if (r.Ok)
        {
            if (string.IsNullOrWhiteSpace(r.Text))
                return OcrTranslateResultFactory.FromRecognition(recognition, OcrErrorCode.TranslationFailed,
                    "翻译服务没有返回可用译文，请稍后重试或更换模型。", sw, elapsed, provider: r.ProviderName);
            return OcrTranslateResultFactory.Success(recognition, r.Text, sw, elapsed, cacheHit: r.CacheHit,
                prompt: r.PromptTokens, completion: r.CompletionTokens, total: r.TotalTokens, provider: r.ProviderName,
                billedPrompt: r.BilledPromptTokens, billedCompletion: r.BilledCompletionTokens,
                billedTotal: r.BilledTotalTokens, billedRequests: r.BilledRequests,
                attempts: r.Attempts, fallbackAttempts: r.FallbackAttempts, fallbackUsed: r.FallbackUsed,
                actualProvider: r.ActualProviderName);
        }

        var code = r.IsCanceled || ct.IsCancellationRequested
            ? OcrErrorCode.Canceled
            : r.IsBudgetBlocked
                ? OcrErrorCode.BudgetBlocked
                : OcrErrorCode.TranslationFailed;
        var error = string.IsNullOrWhiteSpace(r.Error)
            ? (code == OcrErrorCode.Canceled ? "已取消翻译。" : "翻译服务返回错误。")
            : r.Error;
        return OcrTranslateResultFactory.FromRecognition(recognition, code, error, sw, elapsed,
            budgetBlocked: r.IsBudgetBlocked, cacheHit: r.CacheHit, prompt: r.PromptTokens, completion: r.CompletionTokens,
            total: r.TotalTokens, provider: r.ProviderName);
    }
}

/// <summary>把识别结果映射为统一翻译结果（处理预检：失败透传、空结果、取消、正常后再交给委托）。</summary>
internal static class OcrTranslateResultFactory
{
    public static OcrTranslateResult InvalidArgument(string? lang, string error, Stopwatch sw) => new()
    {
        Ok = false, ErrorCode = OcrErrorCode.InvalidArgument, Error = error, RequestedLanguage = (lang ?? "").Trim(),
        ElapsedMs = sw.ElapsedMilliseconds,
    };

    /// <summary>返回非 null 表示无需调用翻译委托（识别失败／未识别到文字／已取消）。</summary>
    public static OcrTranslateResult? Precheck(OcrRecognitionResult rec, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        if (!rec.Ok)
            return FromRecognition(rec, rec.ErrorCode == OcrErrorCode.None ? OcrErrorCode.EngineFailure : rec.ErrorCode,
                string.IsNullOrWhiteSpace(rec.Error) ? "OCR 识别失败。" : rec.Error, sw);
        if (rec.IsEmpty || string.IsNullOrWhiteSpace(rec.NormalizedText))
            return FromRecognition(rec, OcrErrorCode.NoText, "未识别到可翻译的文字。", sw);
        if (ct.IsCancellationRequested)
            return FromRecognition(rec, OcrErrorCode.Canceled, "已取消翻译。", sw);
        return null;
    }

    public static OcrTranslateResult Success(OcrRecognitionResult rec, string translated, Stopwatch sw, long translateMs,
        bool cacheHit = false, long prompt = 0, long completion = 0, long total = 0, string provider = "",
        long billedPrompt = 0, long billedCompletion = 0, long billedTotal = 0, int billedRequests = 0,
        int attempts = 0, int fallbackAttempts = 0, bool fallbackUsed = false, string? actualProvider = null) => new()
    {
        Ok = true, ErrorCode = OcrErrorCode.None, Error = "", IsBudgetBlocked = false,
        RequestedLanguage = rec.RequestedLanguage, UsedLanguage = rec.UsedLanguage,
        RawText = rec.RawText, NormalizedText = rec.NormalizedText, TranslatedText = translated, Lines = rec.Lines,
        ElapsedMs = rec.ElapsedMs + sw.ElapsedMilliseconds, CaptureElapsedMs = rec.CaptureElapsedMs,
        OcrElapsedMs = rec.RecognitionElapsedMs, TranslateElapsedMs = translateMs,
        CacheHit = cacheHit, PromptTokens = prompt, CompletionTokens = completion, TotalTokens = total,
        BilledPromptTokens = billedPrompt, BilledCompletionTokens = billedCompletion, BilledTotalTokens = billedTotal,
        BilledRequests = billedRequests, Attempts = attempts, FallbackAttempts = fallbackAttempts, FallbackUsed = fallbackUsed,
        ActualProviderName = string.IsNullOrWhiteSpace(actualProvider) ? (provider ?? "") : actualProvider!,
        ProviderName = provider ?? "", Recognition = rec,
    };

    public static OcrTranslateResult FromRecognition(OcrRecognitionResult? rec, OcrErrorCode code, string error, Stopwatch sw,
        long? translateMs = null, bool budgetBlocked = false, bool cacheHit = false, long prompt = 0, long completion = 0,
        long total = 0, string? provider = null) => new()
    {
        Ok = false, ErrorCode = code, Error = error ?? "", IsBudgetBlocked = budgetBlocked,
        RequestedLanguage = rec?.RequestedLanguage ?? "", UsedLanguage = rec?.UsedLanguage,
        RawText = rec?.RawText ?? "", NormalizedText = rec?.NormalizedText ?? "", TranslatedText = "",
        Lines = rec?.Lines ?? Array.Empty<OcrTextLine>(),
        ElapsedMs = (rec?.ElapsedMs ?? 0) + sw.ElapsedMilliseconds,
        CaptureElapsedMs = rec?.CaptureElapsedMs ?? 0, OcrElapsedMs = rec?.RecognitionElapsedMs ?? 0,
        TranslateElapsedMs = translateMs ?? 0, CacheHit = cacheHit,
        PromptTokens = prompt, CompletionTokens = completion, TotalTokens = total, ProviderName = provider ?? "",
        Recognition = rec,
    };
}
