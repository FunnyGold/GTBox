using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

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
    private const uint ModAlt = 0x0001, ModControl = 0x0002, ModShift = 0x0004;
    private const uint VkF9 = 0x78;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private HwndSource? _clipboardHotkeySource;
    private bool _clipboardHotkeyRegistered;
    private ClipboardTranslateWindow? _clipboardTranslateWindow;
    private bool _clipboardTranslating;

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
        }
        catch { }
        _clipboardHotkeyRegistered = false;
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
        return IntPtr.Zero;
    }

    private void OnClipboardTranslateClick(object sender, RoutedEventArgs e) => _ = TriggerClipboardTranslateAsync();

    private ClipboardTranslateWindow EnsureClipboardWindow()
    {
        if (_clipboardTranslateWindow is { IsLoaded: true } existing) return existing;
        var win = new ClipboardTranslateWindow();
        win.RetryRequested += () => _ = TriggerClipboardTranslateAsync();
        win.Closed += (_, _) => { if (ReferenceEquals(_clipboardTranslateWindow, win)) _clipboardTranslateWindow = null; };
        _clipboardTranslateWindow = win;
        return win;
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
}
