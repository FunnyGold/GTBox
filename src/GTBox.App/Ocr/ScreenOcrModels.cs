namespace GTBox.App.Ocr;

/// <summary>屏幕／截图矩形，单位：物理像素（Windows 虚拟桌面坐标系，可为负）。</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>
    /// 把 WPF 的 DIP 矩形换算成物理像素矩形（向外取整，保证包含原选区）。
    /// <paramref name="dpiScaleX"/>／<paramref name="dpiScaleY"/> 取该选区所在窗口的
    /// <c>VisualTreeHelper.GetDpi(window).DpiScaleX/Y</c>；混合 DPI 多屏需按选区所在显示器取值。
    /// </summary>
    public static PixelRect FromDip(double leftDip, double topDip, double widthDip, double heightDip,
        double dpiScaleX, double dpiScaleY)
    {
        if (!(dpiScaleX > 0) || !(dpiScaleY > 0) || double.IsInfinity(dpiScaleX) || double.IsInfinity(dpiScaleY))
            throw new ArgumentOutOfRangeException(nameof(dpiScaleX), "DPI 缩放必须为正的有限数。");
        if (widthDip <= 0 || heightDip <= 0)
            return new PixelRect((int)Math.Floor(leftDip * dpiScaleX), (int)Math.Floor(topDip * dpiScaleY), 0, 0);
        var x = (int)Math.Floor(leftDip * dpiScaleX);
        var y = (int)Math.Floor(topDip * dpiScaleY);
        var right = (int)Math.Ceiling((leftDip + widthDip) * dpiScaleX);
        var bottom = (int)Math.Ceiling((topDip + heightDip) * dpiScaleY);
        return new PixelRect(x, y, Math.Max(0, right - x), Math.Max(0, bottom - y));
    }
}

/// <summary>OCR 服务失败分类；成功为 <see cref="None"/>。</summary>
public enum OcrErrorCode
{
    None = 0,
    /// <summary>参数非法（空语言、空委托、非法矩形等）。</summary>
    InvalidArgument,
    /// <summary>PNG 字节为空、损坏或不是可解码图片。</summary>
    InvalidImage,
    /// <summary>图片尺寸超过 Windows OCR 引擎上限。</summary>
    ImageTooLarge,
    /// <summary>请求的语言没有显式映射（绝不猜测／回退到别的语言）。</summary>
    LanguageUnsupported,
    /// <summary>映射存在，但本机没有可用的对应 Windows OCR 语言包／引擎。</summary>
    LanguageUnavailable,
    /// <summary>屏幕截图失败（无交互桌面、区域越界、GDI 异常等）。</summary>
    CaptureFailed,
    /// <summary>识别超时（底层 WinRT 调用可能仍在后台收尾，但调用方已得到明确失败）。</summary>
    Timeout,
    /// <summary>调用方取消。</summary>
    Canceled,
    /// <summary>Windows OCR 引擎运行异常。</summary>
    EngineFailure,
    /// <summary>识别成功但没有任何可用文字（不调用翻译）。</summary>
    NoText,
    /// <summary>翻译委托抛异常、返回空译文或返回失败。</summary>
    TranslationFailed,
    /// <summary>翻译被预算上限拒绝（沿用 M1 预算熔断，未发 provider 请求）。</summary>
    BudgetBlocked,
}

/// <summary>显式语言解析结果：请求标签 → 本机实际可用的 Windows OCR 标签。不命中时不回退。</summary>
public sealed class OcrLanguageResolution
{
    /// <summary>映射已知且本机找到可用引擎标签。</summary>
    public bool Ok { get; init; }
    /// <summary>请求标签是否在显式映射表中（不代表本机已安装）。</summary>
    public bool Known { get; init; }
    public string RequestedLanguage { get; init; } = "";
    /// <summary>实际传给 Windows OCR 的标签（如 ja-JP / en-US / zh-Hans-CN）；失败为 null。</summary>
    public string? WindowsTag { get; init; }
    public string Error { get; init; } = "";
    /// <summary>显式支持的应用层语言别名（文档展示用）。</summary>
    public IReadOnlyList<string> SupportedRequestLanguages { get; init; } = Array.Empty<string>();
    /// <summary>该请求允许匹配的本机标签候选（按优先级，如 zh-CN → zh-Hans-CN, zh-CN）。</summary>
    public IReadOnlyList<string> CandidateTags { get; init; } = Array.Empty<string>();
    /// <summary>本机 OcrService.AvailableLanguages() 的当前快照。</summary>
    public IReadOnlyList<string> AvailableTags { get; init; } = Array.Empty<string>();
}

/// <summary>一行 OCR 结果：原始行文本、归一化文本、以及相对截图左上角的物理像素包围盒。</summary>
public sealed record OcrTextLine(
    string RawText,
    string Text,
    float Left,
    float Top,
    float Width,
    float Height);

/// <summary>屏幕截图结果（内存 PNG，不落盘）。</summary>
public sealed class ScreenCaptureResult
{
    public bool Ok { get; init; }
    public OcrErrorCode ErrorCode { get; init; }
    public string Error { get; init; } = "";
    /// <summary>成功时为内存中的 PNG 字节；失败为 null。调用方负责不要持久化截图。</summary>
    public byte[]? Png { get; init; }
    /// <summary>实际截取的物理像素区域。</summary>
    public PixelRect Region { get; init; }
    public int ImageWidth { get; init; }
    public int ImageHeight { get; init; }
    public long ElapsedMs { get; init; }
    public bool IsCanceled => ErrorCode == OcrErrorCode.Canceled;
}

/// <summary>OCR 识别结果（不含翻译）。失败不抛异常，通过 Ok=false + ErrorCode + Error 表达。</summary>
public sealed class OcrRecognitionResult
{
    public bool Ok { get; init; }
    public OcrErrorCode ErrorCode { get; init; }
    /// <summary>可直接展示的中文错误提示；成功时为空串。</summary>
    public string Error { get; init; } = "";
    public bool IsCanceled => ErrorCode == OcrErrorCode.Canceled;
    /// <summary>识别成功但没有任何文字（空图／纯色图）：Ok=true, IsEmpty=true。</summary>
    public bool IsEmpty { get; init; }
    public string RequestedLanguage { get; init; } = "";
    /// <summary>本次实际使用的 Windows OCR 标签（如 ja-JP）；语言不可用／未识别时为 null。</summary>
    public string? UsedLanguage { get; init; }
    /// <summary>原始行文本（各行 Trim 后以 '\n' 连接），保留 Windows OCR 插入的 CJK 空格。</summary>
    public string RawText { get; init; } = "";
    /// <summary>归一化后的文本（各行归一化、丢弃空行，以 '\n' 连接）；翻译应使用此文本。</summary>
    public string NormalizedText { get; init; } = "";
    public IReadOnlyList<OcrTextLine> Lines { get; init; } = Array.Empty<OcrTextLine>();
    /// <summary>总耗时：截图（若有）+ 识别。</summary>
    public long ElapsedMs { get; init; }
    public long CaptureElapsedMs { get; init; }
    public long RecognitionElapsedMs { get; init; }
    public int ImageWidth { get; init; }
    public int ImageHeight { get; init; }
    /// <summary>由区域截图识别时，为截图使用的物理像素矩形；纯 PNG 识别为 null。</summary>
    public PixelRect? Region { get; init; }
}

/// <summary>
/// OCR → 归一化 → 翻译 的单次结果。Ok=true 表示识别到文字且得到非空译文。
/// 与 H1-M1 <c>ClipboardTranslateResult</c> 字段语义保持一致（CacheHit / tokens / ProviderName / IsBudgetBlocked）。
/// </summary>
public sealed class OcrTranslateResult
{
    public bool Ok { get; init; }
    public OcrErrorCode ErrorCode { get; init; }
    /// <summary>可直接展示的中文错误提示；成功时为空串。</summary>
    public string Error { get; init; } = "";
    public bool IsCanceled => ErrorCode == OcrErrorCode.Canceled;
    public bool IsBudgetBlocked { get; init; }
    public string RequestedLanguage { get; init; } = "";
    /// <summary>本次实际使用的 Windows OCR 标签；未进行识别时为 null。</summary>
    public string? UsedLanguage { get; init; }
    public string RawText { get; init; } = "";
    public string NormalizedText { get; init; } = "";
    /// <summary>成功时为译文；失败为空串。</summary>
    public string TranslatedText { get; init; } = "";
    public IReadOnlyList<OcrTextLine> Lines { get; init; } = Array.Empty<OcrTextLine>();
    public long ElapsedMs { get; init; }
    public long CaptureElapsedMs { get; init; }
    public long OcrElapsedMs { get; init; }
    public long TranslateElapsedMs { get; init; }
    /// <summary>译文是否来自共享翻译缓存（仅真实 VM 委托路径会置位）。</summary>
    public bool CacheHit { get; init; }
    public long PromptTokens { get; init; }
    public long CompletionTokens { get; init; }
    public long TotalTokens { get; init; }
    /// <summary>F-07：本次请求所有尝试（含回退失败尝试）实际入账总账的 tokens；TotalTokens 仍为最后一次尝试。</summary>
    public long BilledPromptTokens { get; init; }
    public long BilledCompletionTokens { get; init; }
    public long BilledTotalTokens { get; init; }
    public int BilledRequests { get; init; }
    public int Attempts { get; init; }
    public int FallbackAttempts { get; init; }
    public bool FallbackUsed { get; init; }
    /// <summary>实际返回译文的引擎名（回退成功时可能与开始快照的主引擎不同）。</summary>
    public string ActualProviderName { get; init; } = "";
    public string ProviderName { get; init; } = "";
    /// <summary>底层识别结果（含原始行/坐标）；未进行识别时为 null。</summary>
    public OcrRecognitionResult? Recognition { get; init; }
}
