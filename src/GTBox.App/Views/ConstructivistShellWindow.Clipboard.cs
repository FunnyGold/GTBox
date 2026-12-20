using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using GTBox.App.Ocr;

namespace GTBox.App.Views;

/// <summary>
/// F-33：剪贴板读/写小重试策略。只对“剪贴板被其它进程占用”类 <see cref="ExternalException"/>（CLIPBRD_E_CANT_OPEN 等）
/// 重试，最多 3 次、默认间隔 50ms；其它异常立即抛出；重试耗尽抛出最后一次原始异常供 UI 保留原错误提示。
/// 异步版不切线程（保留调用方同步上下文），保证 WPF Clipboard 的 STA 调用始终在 UI 线程执行。
/// </summary>
internal static class ClipboardRetryPolicy
{
    public const int DefaultAttempts = 3;
    public const int DefaultDelayMs = 50;

    public static T Run<T>(Func<T> action, int attempts = DefaultAttempts, int delayMs = DefaultDelayMs)
    {
        Exception? last = null;
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            try { return action(); }
            catch (ExternalException ex)
            {
                last = ex;
                if (attempt >= attempts) break;
                if (delayMs > 0) Thread.Sleep(delayMs);
            }
        }
        throw last!;
    }

    public static void Run(Action action, int attempts = DefaultAttempts, int delayMs = DefaultDelayMs)
        => Run(() => { action(); return true; }, attempts, delayMs);

    public static async Task<T> RunAsync<T>(Func<T> action, CancellationToken ct = default,
        int attempts = DefaultAttempts, int delayMs = DefaultDelayMs)
    {
        Exception? last = null;
        for (var attempt = 1; attempt <= attempts; attempt++)
        {
            try { return action(); }
            catch (ExternalException ex)
            {
                last = ex;
                if (attempt >= attempts) break;
            }
            // 故意不 ConfigureAwait(false)：重试必须回到调用方（UI）线程，WPF Clipboard 需要 STA。
            await Task.Delay(Math.Max(0, delayMs), ct);
        }
        throw last!;
    }
}

/// <summary>
/// H1-M1 剪贴板取词翻译：全局热键 Ctrl+Alt+Shift+F9 或翻译中心按钮 → 读取剪贴板纯文本 →
/// 调 MainViewModel.TranslateClipboardTextAsync（复用 LocalTranslationServer 的术语/控制码/缓存/预算/usage）→ 显示浮窗。
/// 不读取屏幕、不修改游戏文件。
/// </summary>
public partial class ConstructivistShellWindow
{
    private const int WmHotkey = 0x0312;
    private const int ClipboardHotkeyId = 0x4754; // 'GT'
    private const int ScreenshotHotkeyId = 0x4755; // 'GU'
    private const uint ModAlt = 0x0001, ModControl = 0x0002, ModShift = 0x0004;
    private const uint VkF9 = 0x78;
    private const uint VkF8 = 0x77;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private HwndSource? _clipboardHotkeySource;
    private bool _clipboardHotkeyRegistered;
    private bool _screenshotHotkeyRegistered;
    private ClipboardTranslateWindow? _clipboardTranslateWindow;
    private bool _clipboardTranslateWindowClosed = true;
    /// <summary>F-22：当前 OCR 语言（最近一次成功 OCR 使用或 OCR 模式下切换后的应用层标签）。</summary>
    private string? _lastOcrLang;
    private bool _ocrSelecting;
    private CancellationTokenSource? _clipboardOperationCts;
    private long _clipboardRequestSeq;
    /// <summary>F-23：主窗关闭流程已开始；不再接受新的剪贴板/OCR/重译请求。</summary>
    private bool _clipboardShuttingDown;

    private void InitClipboardHotkey()
    {
        // F-23：VM 进入关闭（OnClosing）时先取消在途剪贴板/OCR 操作，再有限等待底层翻译退出（≤2s）。
        // 使用 -= 后再 +=，避免重复初始化时叠加订阅。
        _vm.ClipboardOperationShutdownRequested -= OnClipboardShutdownRequested;
        _vm.ClipboardOperationShutdownRequested += OnClipboardShutdownRequested;
        // F-22：OCR 语言下拉切换要在浮窗处于 OCR 模式时即时同步翻译源语言（不改 XAML，直接在代码中挂事件）。
        try
        {
            if (OcrLanguageCombo is not null)
            {
                OcrLanguageCombo.SelectionChanged -= OnOcrLanguageSelectionChanged;
                OcrLanguageCombo.SelectionChanged += OnOcrLanguageSelectionChanged;
            }
        }
        catch (Exception ex) { GTBox.Core.Log.Warn("挂接 OCR 语言下拉切换事件失败：" + ex.Message); }

        SourceInitialized += (_, _) =>
        {
            try
            {
                var helper = new WindowInteropHelper(this);
                var source = HwndSource.FromHwnd(helper.Handle);
                if (source is null) return;
                _clipboardHotkeySource = source;
                source.AddHook(ClipboardHotkeyWndProc);
                _clipboardHotkeyRegistered = RegisterHotKey(helper.Handle, ClipboardHotkeyId, ModControl | ModAlt | ModShift, VkF9);
                _screenshotHotkeyRegistered = RegisterHotKey(helper.Handle, ScreenshotHotkeyId, ModControl | ModAlt | ModShift, VkF8);
            }
            catch { /* 热键失败不影响按钮入口 */ }
        };
    }

    private void DisposeClipboardHotkey()
    {
        // F-23：关闭流程第一步就禁止新操作并显式取消在途 token，不再依赖浮窗 Closed 事件是否能够触发
        //（例如剪贴板读取重试期间/OCR 框选尚未创建浮窗时）。取消后旧请求的 await 续体因代际失效与窗口已关而安全退出。
        OnClipboardShutdownRequested();
        try
        {
            if (_clipboardHotkeyRegistered)
            {
                var helper = new WindowInteropHelper(this);
                UnregisterHotKey(helper.Handle, ClipboardHotkeyId);
            }
            if (_screenshotHotkeyRegistered)
            {
                var helper = new WindowInteropHelper(this);
                UnregisterHotKey(helper.Handle, ScreenshotHotkeyId);
            }
        }
        catch { }
        _clipboardHotkeyRegistered = false;
        _screenshotHotkeyRegistered = false;
        try { _clipboardHotkeySource?.RemoveHook(ClipboardHotkeyWndProc); } catch { }
        _clipboardHotkeySource = null;
        try { _clipboardTranslateWindow?.Close(); } catch { }
        _clipboardTranslateWindow = null;
        _clipboardTranslateWindowClosed = true;
    }

    /// <summary>F-23：取消当前剪贴板/OCR/重译在途操作并阻止后续新操作（可重复调用，幂等）。</summary>
    private void OnClipboardShutdownRequested()
    {
        _clipboardShuttingDown = true;
        CancelClipboardOperation();
    }

    private IntPtr ClipboardHotkeyWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && wParam.ToInt32() == ClipboardHotkeyId)
        {
            handled = true;
            Dispatcher.BeginInvoke(new Action(() => _ = TriggerClipboardTranslateAsync()));
        }
        else if (msg == WmHotkey && wParam.ToInt32() == ScreenshotHotkeyId)
        {
            handled = true;
            Dispatcher.BeginInvoke(new Action(() => _ = TriggerScreenshotOcrAsync()));
        }
        return IntPtr.Zero;
    }

    private void OnClipboardTranslateClick(object sender, RoutedEventArgs e) => _ = TriggerClipboardTranslateAsync();
    private void OnScreenshotOcrClick(object sender, RoutedEventArgs e) => _ = TriggerScreenshotOcrAsync();

    private ClipboardTranslateWindow EnsureClipboardWindow()
    {
        // F-30：已关闭的旧窗口即使 IsLoaded 仍为 true 也不能复用（Closed 事件会置关闭标志并清空字段）。
        if (!_clipboardTranslateWindowClosed && _clipboardTranslateWindow is { IsLoaded: true } existing) return existing;
        var win = new ClipboardTranslateWindow();
        win.RetryRequested += OnClipboardWindowRetryRequested;
        win.Closed += (_, _) =>
        {
            if (ReferenceEquals(_clipboardTranslateWindow, win))
            {
                _clipboardTranslateWindowClosed = true;
                _clipboardTranslateWindow = null;
                // 浮窗被关闭/Esc：取消在途翻译，已关闭的窗口不再接收结果（不再误报异常或继续计费）。
                CancelClipboardOperation();
            }
        };
        _clipboardTranslateWindow = win;
        _clipboardTranslateWindowClosed = false;
        return win;
    }

    private void OnClipboardWindowRetryRequested()
    {
        var win = _clipboardTranslateWindow;
        if (win is { IsOcrMode: true, OcrRetryNeedsReselect: true }) _ = TriggerScreenshotOcrAsync();
        else if (win is { IsOcrMode: true }) _ = RetranslateEditedOcrAsync(win);
        else _ = TriggerClipboardTranslateAsync();
    }

    /// <summary>开始新一轮剪贴板/OCR 操作：取消旧请求并递增代际，旧回调因代际不匹配而不能再写窗口。</summary>
    private CancellationTokenSource BeginClipboardOperation(out long seq)
    {
        var old = _clipboardOperationCts;
        var cts = new CancellationTokenSource();
        _clipboardOperationCts = cts;
        seq = Interlocked.Increment(ref _clipboardRequestSeq);
        try { old?.Cancel(); } catch { }
        return cts;
    }

    private void EndClipboardOperation(CancellationTokenSource cts)
    {
        if (ReferenceEquals(_clipboardOperationCts, cts)) _clipboardOperationCts = null;
        try { cts.Dispose(); } catch { }
    }

    private void CancelClipboardOperation()
    {
        Interlocked.Increment(ref _clipboardRequestSeq);
        var cts = _clipboardOperationCts;
        _clipboardOperationCts = null;
        try { cts?.Cancel(); } catch { }
    }

    private bool IsCurrentRequest(long seq) => seq == Interlocked.Read(ref _clipboardRequestSeq);

    private static bool IsAlive(ClipboardTranslateWindow? win) => win is { IsLoaded: true };

    private static void ShowIfHidden(ClipboardTranslateWindow win)
    {
        // 注意：新建窗口第一次 Show() 之前 IsLoaded=false；这里不能用 IsLoaded 作为门槛，否则首次弹窗永远不显示。
        // 已关闭的旧窗口不会走到这里（Closed 会清空 _clipboardTranslateWindow 并递增代际，IsAlive/IsCurrentRequest 已过滤）。
        if (!win.IsVisible) win.Show();
    }

    /// <summary>
    /// F-33：直接单次调用 <see cref="Clipboard.GetText()"/>（不再 ContainsText+GetText 两次非原子 Win32 调用）；
    /// 剪贴板被其它进程短暂占用（ExternalException / CLIPBRD_E_CANT_OPEN）时最多重试 3 次、间隔 50ms。
    /// 重试耗尽仍失败则抛出最后一次原始异常，由调用方显示原始错误。取消令牌用于放弃重试间隔。
    /// </summary>
    private static async Task<string> ReadClipboardTextWithRetryAsync(CancellationToken ct)
        => await ClipboardRetryPolicy.RunAsync(() => Clipboard.GetText() ?? "", ct);

    /// <summary>
    /// F-22：只有当前确实存在 OCR 模式浮窗时才把 OCR 下拉语言同步到翻译源语言；剪贴板模式不覆盖用户手动选择。
    /// </summary>
    private void OnOcrLanguageSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        try
        {
            var win = _clipboardTranslateWindow;
            if (win is not { IsLoaded: true, IsOcrMode: true } || _clipboardTranslateWindowClosed) return;
            var lang = SelectedOcrLanguage();
            _lastOcrLang = lang;
            SyncOcrSourceLanguage(lang);
        }
        catch (Exception ex)
        {
            GTBox.Core.Log.Warn("同步 OCR 语言到翻译源语言失败：" + ex.Message);
        }
    }

    private async Task TriggerClipboardTranslateAsync()
    {
        if (_clipboardShuttingDown || _ocrSelecting) return;
        var cts = BeginClipboardOperation(out var seq);
        ClipboardTranslateWindow? win = null;
        try
        {
            string raw;
            try
            {
                raw = await ReadClipboardTextWithRetryAsync(cts.Token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                if (!IsCurrentRequest(seq)) return;
                try
                {
                    win = EnsureClipboardWindow();
                    win.ShowResult("", "", "读取剪贴板失败：" + ex.Message);
                    win.Topmost = true;
                    ShowIfHidden(win);
                    win.Activate();
                }
                catch (Exception showEx)
                {
                    GTBox.Core.Log.Warn("显示剪贴板读取失败提示失败：" + showEx.Message);
                }
                return;
            }
            if (!IsCurrentRequest(seq)) return;

            win = EnsureClipboardWindow();
            var text = raw.Trim();
            if (text.Length == 0)
            {
                win.ShowResult("", "", "剪贴板里没有可翻译的文本。先复制一段文字，再按 Ctrl+Alt+Shift+F9 或点“重新翻译”。");
                ShowIfHidden(win);
                win.Activate();
                return;
            }

            win.ShowLoading(text);
            ShowIfHidden(win);
            win.Activate();

            var result = await _vm.TranslateClipboardTextAsync(text, cts.Token);
            if (!IsCurrentRequest(seq) || !IsAlive(win)) return;
            if (result.Ok)
            {
                if (string.IsNullOrEmpty(result.Text))
                {
                    win.ShowResult(result.SourceText, "", "剪贴板内容没有需要翻译的文本。");
                }
                else
                {
                    var shownProvider = result.FallbackUsed && !string.IsNullOrWhiteSpace(result.ActualProviderName) ? result.ActualProviderName : result.ProviderName;
                    var tokenText = FormatTokenPart(result.TotalTokens, result.BilledTotalTokens, result.BilledRequests, result.Attempts, result.FallbackUsed, result.CacheHit);
                    var info = $"完成 · {shownProvider} · {tokenText} · {result.ElapsedMs} ms";
                    win.ShowResult(result.SourceText, result.Text, info);
                }
            }
            else if (result.IsBudgetBlocked)
            {
                win.ShowResult(result.SourceText, "", "未翻译：已达 token 预算上限（未发起请求）。请到 设置→翻译引擎 调整预算或清零累计。");
            }
            else if (result.IsCanceled)
            {
                win.ShowResult(result.SourceText, "", "已取消翻译。");
            }
            else
            {
                win.ShowResult(result.SourceText, "", "翻译失败：" + result.Error);
            }
            win.Topmost = true;
            ShowIfHidden(win);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // 被新的 F8/F9 请求取代或浮窗关闭：旧回调静默退出，不写已关闭窗口。
        }
        catch (Exception ex)
        {
            if (!IsCurrentRequest(seq)) return;
            try
            {
                // F-30：catch 不复用可能已关闭的局部旧 win；统一由 EnsureClipboardWindow 取当前/重建窗口。
                win = EnsureClipboardWindow();
                win.ShowResult("", "", "剪贴板翻译异常：" + ex.Message);
                win.Topmost = true;
                ShowIfHidden(win);
                win.Activate();
            }
            catch (Exception showEx)
            {
                GTBox.Core.Log.Warn("显示剪贴板翻译异常提示失败：" + showEx.Message);
            }
        }
        finally
        {
            EndClipboardOperation(cts);
        }
    }

    // ───────────────────────── H1-M2：截图取词 OCR ─────────────────────────

    private string SelectedOcrLanguage()
    {
        if (OcrLanguageCombo?.SelectedItem is ComboBoxItem { Tag: string tag } && !string.IsNullOrWhiteSpace(tag)) return tag;
        return "ja-JP";
    }

    private void SyncOcrSourceLanguage(string lang)
    {
        var code = lang switch { "en-US" => "en", "zh-CN" => "zh-CN", _ => "ja" };
        if (string.Equals(_vm.Settings.SourceLang, code, StringComparison.OrdinalIgnoreCase)) return;
        var opt = _vm.SourceOptions?.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.OrdinalIgnoreCase));
        if (opt is not null) _vm.SelectedSourceLang = opt;
    }

    private static string FormatOcrTranslationInfo(OcrTranslateResult r, string lang)
    {
        var used = r.UsedLanguage ?? r.Recognition?.UsedLanguage ?? lang;
        var shownProvider = r.FallbackUsed && !string.IsNullOrWhiteSpace(r.ActualProviderName) ? r.ActualProviderName : r.ProviderName;
        var info = $"完成 · OCR {used} · 截图 {r.CaptureElapsedMs}ms · 识别 {r.OcrElapsedMs}ms · 翻译 {r.TranslateElapsedMs}ms · {shownProvider}";
        info += " · " + FormatTokenPart(r.TotalTokens, r.BilledTotalTokens, r.BilledRequests, r.Attempts, r.FallbackUsed, r.CacheHit);
        return info;
    }

    /// <summary>F-07：回退场景下旧 TotalTokens 只含最后一次成功尝试；状态行改用所有尝试实际入账的 billed 合计并标注含回退。</summary>
    private static string FormatTokenPart(long totalTokens, long billedTotal, int billedRequests, int attempts, bool fallbackUsed, bool cacheHit)
    {
        if (cacheHit) return "缓存命中（0 token）";
        var tokens = billedTotal > 0 ? billedTotal : totalTokens;
        var hadRetry = fallbackUsed || attempts > 1 || billedRequests > 1;
        return hadRetry ? $"共 {tokens} tokens（含回退尝试）" : $"{tokens} tokens";
    }

    /// <summary>H1-M2：全屏遮罩框选→显式语言 OCR→归一化→复用 M1 翻译管线→可编辑原文的浮窗。</summary>
    private async Task TriggerScreenshotOcrAsync()
    {
        if (_clipboardShuttingDown || _ocrSelecting) return;
        var cts = BeginClipboardOperation(out var seq);
        ClipboardTranslateWindow? win = null;
        try
        {
            // 浮窗是置顶的：框选前先藏起来，避免它盖住待取词区域/被截进截图；若取消框选则恢复显示。
            try
            {
                if (_clipboardTranslateWindow is { IsLoaded: true, IsVisible: true } prev)
                {
                    prev.Hide();
                    win = prev;
                }
            }
            catch { }
            _ocrSelecting = true;
            PixelRect? rect = null;
            try
            {
                var overlay = new RegionSelectOverlay();
                overlay.ShowDialog();
                rect = overlay.SelectedRect;
            }
            catch (Exception ex)
            {
                if (!IsCurrentRequest(seq)) return;
                try
                {
                    var target = EnsureClipboardWindow();
                    target.ShowOcrResult("", "", "框选区域失败：" + ex.Message, canRetranslate: false);
                    target.Topmost = true;
                    ShowIfHidden(target);
                    target.Activate();
                }
                catch (Exception showEx)
                {
                    GTBox.Core.Log.Warn("显示框选区域失败提示失败：" + showEx.Message);
                }
                return;
            }
            finally { _ocrSelecting = false; }
            if (rect is null)
            {
                // Esc/右键取消：恢复之前隐藏的浮窗（保持原内容），不清空已有译文。
                if (IsCurrentRequest(seq) && IsAlive(win))
                {
                    // F8 开始时已取消旧的 F9/OCR 在途请求；若旧窗还停在加载态，必须改成可重试/可重新框选的明确提示，
                    // 否则恢复出来的是一个按钮全禁用、永远“正在翻译…”的僵尸窗。
                    if (win.IsBusy)
                    {
                        if (win.IsOcrMode)
                            win.ShowOcrResult(win.SourceText, "", "已取消正在进行的 OCR 翻译。可重新框选（点“重新翻译”）或按 Ctrl+Alt+Shift+F8 再试。", canRetranslate: !string.IsNullOrWhiteSpace(win.SourceText));
                        else
                            win.ShowResult(win.SourceText, "", "已取消正在进行的剪贴板翻译。原文保留；可点“重新翻译”或按 Ctrl+Alt+Shift+F9 再试。");
                    }
                    win.Topmost = true;
                    ShowIfHidden(win);
                }
                return;
            }

            var lang = SelectedOcrLanguage();
            // 遮罩已关闭；等桌面刷新一帧后先只截图（此时不显示任何 GTBox 置顶窗），再显示进度浮窗做识别/翻译。
            await Task.Delay(90, cts.Token);
            var cap = await ScreenOcrService.CaptureScreenRegionAsync(rect.Value, cts.Token);
            if (!IsCurrentRequest(seq)) return;
            win = EnsureClipboardWindow();
            if (!cap.Ok || cap.Png is null || cap.Png.Length == 0)
            {
                win.ShowOcrResult("", "", "截图失败：" + (string.IsNullOrWhiteSpace(cap.Error) ? cap.ErrorCode.ToString() : cap.Error), canRetranslate: false);
                win.Topmost = true;
                ShowIfHidden(win);
                win.Activate();
                return;
            }
            win.ShowOcrLoading(lang);
            ShowIfHidden(win);
            win.Activate();
            var rec = await ScreenOcrService.RecognizePngAsync(cap.Png, lang, cts.Token);
            if (!IsCurrentRequest(seq) || !IsAlive(win)) return;
            if (!rec.Ok)
            {
                win.ShowOcrResult(rec.NormalizedText ?? "", "", "截图取词识别失败：" + rec.Error, canRetranslate: false);
                win.Topmost = true;
                return;
            }
            if (rec.IsEmpty)
            {
                win.ShowOcrResult("", "", $"没有识别到文字（OCR 语言 {lang}）。可放大文字、换区域或换语言后重试（Ctrl+Alt+Shift+F8）。", canRetranslate: false);
                win.Topmost = true;
                return;
            }
            var recognized = rec.NormalizedText;
            // F-22：OCR 成功后记录语言并同步源语言；若识别在途时用户已切换 OCR 下拉，以当前下拉为准，避免被旧语言覆盖。
            var currentOcrLang = SelectedOcrLanguage();
            _lastOcrLang = currentOcrLang;
            SyncOcrSourceLanguage(currentOcrLang);
            if (string.Equals(_vm.Settings.SourceLang, _vm.Settings.TargetLang, StringComparison.OrdinalIgnoreCase))
            {
                // 原文可编辑：用户去设置改目标语言后可点“重新翻译”重译这段识别文本，无需重新截图。
                win.ShowOcrResult(recognized, "", $"OCR 识别完成（{rec.UsedLanguage ?? lang} · 截图 {rec.CaptureElapsedMs}ms · 识别 {rec.RecognitionElapsedMs}ms）。当前源语言与目标语言同为 {_vm.Settings.TargetLang}，未调用翻译；请到设置切换目标语言后点“重新翻译”，或选择其它 OCR 语言。");
                win.Topmost = true;
                return;
            }
            win.ShowOcrResult(recognized, "", $"识别完成（{rec.UsedLanguage ?? lang}，{rec.ElapsedMs}ms），正在翻译…");
            var r = await ScreenOcrService.TranslateRecognizedAsync(rec, (text, ct) => _vm.TranslateClipboardTextAsync(text, ct), cts.Token);
            if (!IsCurrentRequest(seq) || !IsAlive(win)) return;
            if (r.Ok)
            {
                win.ShowOcrResult(r.NormalizedText, r.TranslatedText, FormatOcrTranslationInfo(r, lang));
            }
            else if (r.IsBudgetBlocked)
            {
                win.ShowOcrResult(r.NormalizedText, "", "未翻译：" + r.Error);
            }
            else if (r.IsCanceled)
            {
                win.ShowOcrResult(r.NormalizedText, "", "已取消翻译。");
            }
            else
            {
                win.ShowOcrResult(r.NormalizedText, "", "翻译失败：" + r.Error);
            }
            win.Topmost = true;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // 被新的请求取代或窗口关闭：静默退出，不写旧窗口。
        }
        catch (Exception ex)
        {
            if (!IsCurrentRequest(seq)) return;
            try
            {
                // F-30：catch 不复用可能已关闭的局部旧 win；统一由 EnsureClipboardWindow 取当前/重建窗口。
                var target = EnsureClipboardWindow();
                target.ShowOcrResult(target.SourceText, "", "截图取词异常：" + ex.Message, canRetranslate: false);
                target.Topmost = true;
                ShowIfHidden(target);
                target.Activate();
            }
            catch (Exception showEx)
            {
                GTBox.Core.Log.Warn("显示截图取词异常提示失败：" + showEx.Message);
            }
        }
        finally
        {
            EndClipboardOperation(cts);
        }
    }

    /// <summary>OCR 原文可编辑：点“重新翻译”只重译修改后的原文（不重新截图/OCR），仍复用缓存/术语/预算。</summary>
    private async Task RetranslateEditedOcrAsync(ClipboardTranslateWindow win)
    {
        if (_clipboardShuttingDown || !IsAlive(win)) return;
        var edited = (win.SourceText ?? "").Trim();
        if (edited.Length == 0)
        {
            win.ShowOcrResult("", "", "原文为空，请修改或粘贴要翻译的文字后再试。");
            return;
        }

        // F-22：重译前以当前 OCR 下拉语言为准同步翻译源语言（下拉切换时已即时同步，这里兜底确保一致）。
        // 该同步只发生在 OCR 浮窗重译路径；剪贴板 F9 模式不覆盖用户手动选择的源语言。
        var ocrLang = SelectedOcrLanguage();
        _lastOcrLang = ocrLang;
        SyncOcrSourceLanguage(ocrLang);
        if (string.Equals(_vm.Settings.SourceLang, _vm.Settings.TargetLang, StringComparison.OrdinalIgnoreCase))
        {
            // 与首次识别路径一致：源=目标时不误调翻译，只提示切换目标语言或其它 OCR 语言。
            win.ShowOcrResult(edited, "", $"OCR 识别完成（{ocrLang}）。当前源语言与目标语言同为 {_vm.Settings.TargetLang}，未调用翻译；请到设置切换目标语言后点“重新翻译”，或选择其它 OCR 语言。");
            win.Topmost = true;
            ShowIfHidden(win);
            return;
        }
        var cts = BeginClipboardOperation(out var seq);
        win.ShowOcrBusy("正在翻译修改后的 OCR 原文…");
        try
        {
            var result = await _vm.TranslateClipboardTextAsync(edited, cts.Token);
            if (!IsCurrentRequest(seq) || !IsAlive(win)) return;
            if (result.Ok)
            {
                if (string.IsNullOrEmpty(result.Text)) win.ShowOcrResult(result.SourceText, "", "原文没有需要翻译的文本。");
                else
                {
                    var shownProvider = result.FallbackUsed && !string.IsNullOrWhiteSpace(result.ActualProviderName) ? result.ActualProviderName : result.ProviderName;
                    var tokenText = FormatTokenPart(result.TotalTokens, result.BilledTotalTokens, result.BilledRequests, result.Attempts, result.FallbackUsed, result.CacheHit);
                    win.ShowOcrResult(result.SourceText, result.Text, $"已完成（重译修改后的原文）· {shownProvider} · {tokenText} · {result.ElapsedMs} ms");
                }
            }
            else if (result.IsBudgetBlocked) win.ShowOcrResult(result.SourceText, "", "未翻译：已达 token 预算上限（未发起请求）。");
            else if (result.IsCanceled) win.ShowOcrResult(result.SourceText, "", "已取消翻译。");
            else win.ShowOcrResult(result.SourceText, "", "翻译失败：" + result.Error);
            win.Topmost = true;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            if (!IsCurrentRequest(seq)) return;
            try
            {
                // F-30：catch 不复用可能已关闭的局部旧 win；统一由 EnsureClipboardWindow 取当前/重建窗口。
                var target = EnsureClipboardWindow();
                target.ShowOcrResult(edited, "", "重译异常：" + ex.Message);
                target.Topmost = true;
                ShowIfHidden(target);
                target.Activate();
            }
            catch (Exception showEx)
            {
                GTBox.Core.Log.Warn("显示 OCR 重译异常提示失败：" + showEx.Message);
            }
        }
        finally
        {
            EndClipboardOperation(cts);
        }
    }
}
