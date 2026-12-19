using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using GTBox.App.Ocr;

namespace GTBox.App.Views;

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
    private bool _clipboardTranslating;
    private bool _ocrTranslating;
    private bool _ocrSelecting;

    private void InitClipboardHotkey()
    {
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
        if (_clipboardTranslateWindow is { IsLoaded: true } existing) return existing;
        var win = new ClipboardTranslateWindow();
        win.RetryRequested += OnClipboardWindowRetryRequested;
        win.Closed += (_, _) => { if (ReferenceEquals(_clipboardTranslateWindow, win)) _clipboardTranslateWindow = null; };
        _clipboardTranslateWindow = win;
        return win;
    }

    private void OnClipboardWindowRetryRequested()
    {
        var win = _clipboardTranslateWindow;
        if (win is { IsOcrMode: true }) _ = RetranslateEditedOcrAsync(win);
        else _ = TriggerClipboardTranslateAsync();
    }

    private async Task TriggerClipboardTranslateAsync()
    {
        if (_clipboardTranslating) return;
        _clipboardTranslating = true;
        ClipboardTranslateWindow? win = null;
        try
        {
            string raw;
            try
            {
                raw = Clipboard.ContainsText() ? (Clipboard.GetText() ?? "") : "";
            }
            catch (Exception ex)
            {
                win = EnsureClipboardWindow();
                win.ShowResult("", "", "读取剪贴板失败：" + ex.Message);
                if (!win.IsVisible) win.Show();
                win.Activate();
                return;
            }

            win = EnsureClipboardWindow();
            var text = raw.Trim();
            if (text.Length == 0)
            {
                win.ShowResult("", "", "剪贴板里没有可翻译的文本。先复制一段文字，再按 Ctrl+Alt+Shift+F9 或点“重新翻译”。");
                if (!win.IsVisible) win.Show();
                win.Activate();
                return;
            }

            win.ShowLoading(text);
            if (!win.IsVisible) win.Show();
            win.Activate();

            var result = await _vm.TranslateClipboardTextAsync(text);
            if (result.Ok)
            {
                if (string.IsNullOrEmpty(result.Text))
                {
                    win.ShowResult(result.SourceText, "", "剪贴板内容没有需要翻译的文本。");
                }
                else
                {
                    var info = $"完成 · {result.ProviderName} · {(result.CacheHit ? "缓存命中（0 token）" : $"{result.TotalTokens} tokens")} · {result.ElapsedMs} ms";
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
            if (!win.IsVisible) win.Show();
        }
        catch (Exception ex)
        {
            try
            {
                win ??= EnsureClipboardWindow();
                win.ShowResult("", "", "剪贴板翻译异常：" + ex.Message);
                if (!win.IsVisible) win.Show();
            }
            catch { }
        }
        finally
        {
            _clipboardTranslating = false;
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
        var info = $"完成 · OCR {used} · 截图 {r.CaptureElapsedMs}ms · 识别 {r.OcrElapsedMs}ms · 翻译 {r.TranslateElapsedMs}ms · {r.ProviderName}";
        info += r.CacheHit ? " · 缓存命中（0 token）" : $" · {r.TotalTokens} tokens";
        return info;
    }

    /// <summary>H1-M2：全屏遮罩框选→显式语言 OCR→归一化→复用 M1 翻译管线→可编辑原文的浮窗。</summary>
    private async Task TriggerScreenshotOcrAsync()
    {
        if (_ocrTranslating || _ocrSelecting) return;
        // 浮窗是置顶的：框选前先藏起来，避免它盖住待取词区域/被截进截图。
        try { if (_clipboardTranslateWindow is { IsVisible: true }) _clipboardTranslateWindow.Hide(); } catch { }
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
            var w = EnsureClipboardWindow();
            w.ShowOcrResult("", "", "框选区域失败：" + ex.Message);
            w.Topmost = true;
            if (!w.IsVisible) w.Show();
            w.Activate();
            _ocrSelecting = false;
            return;
        }
        finally { _ocrSelecting = false; }
        if (rect is null) return;

        var lang = SelectedOcrLanguage();
        _ocrTranslating = true;
        ClipboardTranslateWindow? win = null;
        try
        {
            // 遮罩已关闭；等桌面刷新一帧后先只截图（此时不显示任何 GTBox 置顶窗），再显示进度浮窗做识别/翻译。
            await Task.Delay(90);
            var cap = await ScreenOcrService.CaptureScreenRegionAsync(rect.Value);
            win = EnsureClipboardWindow();
            if (!cap.Ok || cap.Png is null || cap.Png.Length == 0)
            {
                win.ShowOcrResult("", "", "截图失败：" + (string.IsNullOrWhiteSpace(cap.Error) ? cap.ErrorCode.ToString() : cap.Error));
                win.Topmost = true;
                if (!win.IsVisible) win.Show();
                win.Activate();
                return;
            }
            win.ShowOcrLoading(lang);
            if (!win.IsVisible) win.Show();
            win.Activate();
            var rec = await ScreenOcrService.RecognizePngAsync(cap.Png, lang);
            if (!rec.Ok)
            {
                win.ShowOcrResult(rec.NormalizedText ?? "", "", "截图取词识别失败：" + rec.Error);
                win.Topmost = true;
                return;
            }
            if (rec.IsEmpty)
            {
                win.ShowOcrResult("", "", $"没有识别到文字（OCR 语言 {lang}）。可放大文字、换区域或换语言后重试（Ctrl+Alt+Shift+F8）。");
                win.Topmost = true;
                return;
            }
            var recognized = rec.NormalizedText;
            SyncOcrSourceLanguage(lang);
            if (string.Equals(_vm.Settings.SourceLang, _vm.Settings.TargetLang, StringComparison.OrdinalIgnoreCase))
            {
                win.ShowOcrResult(recognized, "", $"OCR 识别完成（{rec.UsedLanguage ?? lang} · 截图 {rec.CaptureElapsedMs}ms · 识别 {rec.RecognitionElapsedMs}ms）。当前源语言与目标语言同为 {_vm.Settings.TargetLang}，未调用翻译；请到设置切换目标语言或选择其它 OCR 语言。");
                win.Topmost = true;
                return;
            }
            win.ShowOcrResult(recognized, "", $"识别完成（{rec.UsedLanguage ?? lang}，{rec.ElapsedMs}ms），正在翻译…");
            var r = await ScreenOcrService.TranslateRecognizedAsync(rec, _vm.TranslateClipboardTextAsync);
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
        catch (Exception ex)
        {
            try
            {
                win ??= EnsureClipboardWindow();
                win.ShowOcrResult(win.SourceText, "", "截图取词异常：" + ex.Message);
                win.Topmost = true;
                if (!win.IsVisible) win.Show();
            }
            catch { }
        }
        finally { _ocrTranslating = false; }
    }

    /// <summary>OCR 原文可编辑：点“重新翻译”只重译修改后的原文（不重新截图/OCR），仍复用缓存/术语/预算。</summary>
    private async Task RetranslateEditedOcrAsync(ClipboardTranslateWindow win)
    {
        if (_ocrTranslating) return;
        var edited = (win.SourceText ?? "").Trim();
        if (edited.Length == 0)
        {
            win.ShowOcrResult("", "", "原文为空，请修改或粘贴要翻译的文字后再试。");
            return;
        }
        _ocrTranslating = true;
        win.ShowOcrBusy("正在翻译修改后的 OCR 原文…");
        try
        {
            var result = await _vm.TranslateClipboardTextAsync(edited);
            if (result.Ok)
            {
                if (string.IsNullOrEmpty(result.Text)) win.ShowOcrResult(result.SourceText, "", "原文没有需要翻译的文本。");
                else win.ShowOcrResult(result.SourceText, result.Text, $"已完成（重译修改后的原文）· {result.ProviderName} · {(result.CacheHit ? "缓存命中（0 token）" : $"{result.TotalTokens} tokens")} · {result.ElapsedMs} ms");
            }
            else if (result.IsBudgetBlocked) win.ShowOcrResult(result.SourceText, "", "未翻译：已达 token 预算上限（未发起请求）。");
            else if (result.IsCanceled) win.ShowOcrResult(result.SourceText, "", "已取消翻译。");
            else win.ShowOcrResult(result.SourceText, "", "翻译失败：" + result.Error);
            win.Topmost = true;
        }
        catch (Exception ex)
        {
            win.ShowOcrResult(edited, "", "重译异常：" + ex.Message);
        }
        finally { _ocrTranslating = false; }
    }
}
