using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;

namespace OcrSpike;

internal static class Native
{
    public const int WM_HOTKEY = 0x0312;
    public const int WM_CLIPBOARDUPDATE = 0x031D;
    public const uint MOD_ALT = 0x0001, MOD_CONTROL = 0x0002, MOD_SHIFT = 0x0004, MOD_NOREPEAT = 0x4000;
    public const uint PM_REMOVE = 0x0001;
    public const uint CF_UNICODETEXT = 13;
    public const uint GMEM_MOVEABLE = 0x0002;
    public const uint KEYEVENTF_KEYUP = 0x0002;
    public static readonly IntPtr HWND_MESSAGE = new(-3);

    [StructLayout(LayoutKind.Sequential)]
    public struct MSG
    {
        public IntPtr hwnd; public uint message; public UIntPtr wParam; public IntPtr lParam;
        public uint time; public int ptX; public int ptY; public uint lPrivate;
    }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }

    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] public static extern bool PeekMessage(out MSG msg, IntPtr hWnd, uint min, uint max, uint remove);
    [DllImport("user32.dll")] public static extern bool TranslateMessage(ref MSG msg);
    [DllImport("user32.dll")] public static extern IntPtr DispatchMessage(ref MSG msg);
    [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] public static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool AddClipboardFormatListener(IntPtr hWnd);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool RemoveClipboardFormatListener(IntPtr hWnd);
    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)] public static extern IntPtr CreateWindowEx(int exStyle, string cls, string title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] public static extern bool DestroyWindow(IntPtr hWnd);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool OpenClipboard(IntPtr hWnd);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool CloseClipboard();
    [DllImport("user32.dll", SetLastError = true)] public static extern bool EmptyClipboard();
    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr GetClipboardData(uint format);
    [DllImport("user32.dll", SetLastError = true)] public static extern IntPtr SetClipboardData(uint format, IntPtr mem);
    [DllImport("user32.dll")] public static extern bool IsClipboardFormatAvailable(uint format);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr GlobalLock(IntPtr mem);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern bool GlobalUnlock(IntPtr mem);
    [DllImport("kernel32.dll", SetLastError = true)] public static extern IntPtr GlobalFree(IntPtr mem);

    public static string ReadClipboardUnicode()
    {
        for (int i = 0; i < 12; i++)
        {
            if (OpenClipboard(IntPtr.Zero))
            {
                try
                {
                    if (!IsClipboardFormatAvailable(CF_UNICODETEXT)) return null;
                    var h = GetClipboardData(CF_UNICODETEXT);
                    if (h == IntPtr.Zero) return null;
                    var p = GlobalLock(h);
                    try { return p == IntPtr.Zero ? null : Marshal.PtrToStringUni(p); }
                    finally { GlobalUnlock(h); }
                }
                finally { CloseClipboard(); }
            }
            Thread.Sleep(30);
        }
        return null;
    }

    public static bool WriteClipboardUnicode(string text)
    {
        for (int i = 0; i < 12; i++)
        {
            if (OpenClipboard(IntPtr.Zero))
            {
                try
                {
                    EmptyClipboard();
                    var bytes = (text.Length + 1) * 2;
                    var h = GlobalAlloc(GMEM_MOVEABLE, (UIntPtr)bytes);
                    if (h == IntPtr.Zero) return false;
                    var p = GlobalLock(h);
                    if (p == IntPtr.Zero) { GlobalFree(h); return false; }
                    try
                    {
                        var chars = (text + "\0").ToCharArray();
                        Marshal.Copy(chars, 0, p, chars.Length);
                    }
                    finally { GlobalUnlock(h); }
                    if (SetClipboardData(CF_UNICODETEXT, h) == IntPtr.Zero) { GlobalFree(h); return false; }
                    return true;
                }
                finally { CloseClipboard(); }
            }
            Thread.Sleep(30);
        }
        return false;
    }

    public static bool ClearClipboard()
    {
        if (OpenClipboard(IntPtr.Zero))
        {
            try { return EmptyClipboard(); }
            finally { CloseClipboard(); }
        }
        return false;
    }

    public static void Pump(int ms, IntPtr? onlyHwnd, Action<MSG> onMessage)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            while (PeekMessage(out var msg, IntPtr.Zero, 0, 0, PM_REMOVE))
            {
                onMessage(msg);
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
            Thread.Sleep(5);
        }
    }
}

internal static class HotkeySpike
{
    private static string Hex(IntPtr v) => "0x" + v.ToInt64().ToString("X");

    public static int Run()
    {
        Console.WriteLine("== 全局热键原型：RegisterHotKey(IntPtr.Zero, id, MOD_ALT|MOD_CONTROL|MOD_SHIFT|MOD_NOREPEAT, VK) + 线程消息队列 ==");
        // Ctrl+Alt+Shift+F9 / F8 / F7，取第一个当前未被其他程序占用的组合，不占用 GTBox 的 Alt+G/F8/Ctrl+K。
        uint[] vks = { 0x78, 0x77, 0x76 };
        string[] names = { "Ctrl+Alt+Shift+F9", "Ctrl+Alt+Shift+F8", "Ctrl+Alt+Shift+F7" };
        uint mods = Native.MOD_ALT | Native.MOD_CONTROL | Native.MOD_SHIFT | Native.MOD_NOREPEAT;
        int id = 0x4F31;
        uint vk = 0; string chord = null; int lastErr = 0; bool registered = false;
        for (int i = 0; i < vks.Length; i++)
        {
            vk = vks[i];
            registered = Native.RegisterHotKey(IntPtr.Zero, id, mods, vk);
            lastErr = Marshal.GetLastWin32Error();
            Console.WriteLine($"RegisterHotKey({names[i]}) => {registered} lastError={lastErr}");
            if (registered) { chord = names[i]; break; }
        }
        if (!registered) { Console.WriteLine("RESULT hotkey_registered=false（所有候选组合都被占用或注册失败）"); return 2; }

        bool triggered = false; long latency = -1;
        try
        {
            // 冲突验证：同一组合第二次注册（不同 id）应失败，Win32 错误码 1409 = ERROR_HOTKEY_ALREADY_REGISTERED。
            bool dup = Native.RegisterHotKey(IntPtr.Zero, id + 1, mods, vk);
            int dupErr = Marshal.GetLastWin32Error();
            Console.WriteLine($"duplicate_register_same_chord => {dup} lastError={dupErr} (1409=ERROR_HOTKEY_ALREADY_REGISTERED)");
            if (dup) Native.UnregisterHotKey(IntPtr.Zero, id + 1);

            // 用系统键事件真实按一次该组合，验证系统热键路由 → WM_HOTKEY。
            var sw = Stopwatch.StartNew();
            byte ctrl = 0x11, alt = 0x12, shift = 0x10;
            try
            {
                Native.keybd_event(ctrl, (byte)Native.MapVirtualKey(ctrl, 0), 0, UIntPtr.Zero);
                Native.keybd_event(alt, (byte)Native.MapVirtualKey(alt, 0), 0, UIntPtr.Zero);
                Native.keybd_event(shift, (byte)Native.MapVirtualKey(shift, 0), 0, UIntPtr.Zero);
                var scan = (byte)Native.MapVirtualKey(vk, 0);
                Native.keybd_event((byte)vk, scan, 0, UIntPtr.Zero);
                Thread.Sleep(40);
                Native.keybd_event((byte)vk, scan, Native.KEYEVENTF_KEYUP, UIntPtr.Zero);
            }
            finally
            {
                Native.keybd_event(shift, (byte)Native.MapVirtualKey(shift, 0), Native.KEYEVENTF_KEYUP, UIntPtr.Zero);
                Native.keybd_event(alt, (byte)Native.MapVirtualKey(alt, 0), Native.KEYEVENTF_KEYUP, UIntPtr.Zero);
                Native.keybd_event(ctrl, (byte)Native.MapVirtualKey(ctrl, 0), Native.KEYEVENTF_KEYUP, UIntPtr.Zero);
            }
            Native.Pump(3000, null, msg =>
            {
                if (msg.message == Native.WM_HOTKEY && unchecked((int)msg.wParam.ToUInt64()) == id && !triggered)
                {
                    triggered = true;
                    latency = sw.ElapsedMilliseconds;
                    long lp = msg.lParam.ToInt64();
                    Console.WriteLine($"WM_HOTKEY received: id={unchecked((int)msg.wParam.ToUInt64())} lParam={Hex(msg.lParam)} (LOWORD=mods 0x{lp & 0xFFFF:X}, HIWORD=VK 0x{(lp >> 16) & 0xFFFF:X}) latency_ms={latency}");
                }
            });
            Console.WriteLine($"injected_chord={chord} triggered={triggered} latency_ms={latency}");
            if (!triggered)
            {
                // 区分“自己的消息泵不工作”与“系统未把注入键当作用户热键”：直接向线程队列投递 WM_HOTKEY 再验泵。
                var tid = GetCurrentThreadId();
                bool posted = PostThreadMessage(tid, Native.WM_HOTKEY, (IntPtr)id, unchecked((IntPtr)(int)(((uint)mods & 0xFFFF) << 16 | vk)));
                long t2 = 0; bool loopOk = false;
                Native.Pump(500, null, msg => { if (msg.message == Native.WM_HOTKEY && unchecked((int)msg.wParam.ToUInt64()) == id) { loopOk = true; t2 = msg.time; } });
                Console.WriteLine($"real_key_injection_triggered=False; post_thread_message_for_pump_test={posted} pump_received={loopOk}");
            }
        }
        finally
        {
            bool unreg = Native.UnregisterHotKey(IntPtr.Zero, id);
            Console.WriteLine($"UnregisterHotKey => {unreg}");
            bool again = Native.RegisterHotKey(IntPtr.Zero, id, mods, vk);
            int againErr = Marshal.GetLastWin32Error();
            Console.WriteLine($"re-register_after_unregister => {again} lastError={againErr}");
            if (again) Native.UnregisterHotKey(IntPtr.Zero, id);
        }
        Console.WriteLine($"RESULT hotkey_registered=true chord={chord} triggered={triggered}");
        return triggered ? 0 : 1;
    }

    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", SetLastError = true)] private static extern bool PostThreadMessage(uint threadId, uint msg, IntPtr wParam, IntPtr lParam);
}

internal static class ClipboardSpike
{
    private static string Hash(string s) => s is null ? "(null)" : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)))[..12];

    private static bool IsTextish(string f) => f is "UnicodeText" or "Text" or "System.String" or "HTML Format" or "Locale" or "OEMText" or "Rich Text Format";

    public static int Run()
    {
        Console.WriteLine("== 剪贴板原型：先只读 ContainsText/GetText，再备份→写入测试标记→监听 WM_CLIPBOARDUPDATE→读回→恢复原剪贴板 ==");
        string origText = null; string[] origFormats = Array.Empty<string>(); string backupError = null;
        var backup = new List<KeyValuePair<string, object>>();
        try
        {
            bool contains = Clipboard.ContainsText();
            origText = contains ? Clipboard.GetText() : null;
            origFormats = Clipboard.GetDataObject()?.GetFormats(false) ?? Array.Empty<string>();
            Console.WriteLine($"ContainsText()={contains} GetText().Length={(origText?.Length ?? 0)} text_sha256_12={Hash(origText)} (原内容不打印)");
            Console.WriteLine("original_formats=" + string.Join(", ", origFormats));
            var dto = Clipboard.GetDataObject();
            if (dto is not null)
            {
                foreach (var f in origFormats)
                {
                    try { backup.Add(new KeyValuePair<string, object>(f, dto.GetData(f, false))); }
                    catch (Exception ex) { backupError = f + ": " + ex.GetType().Name + " " + ex.Message; }
                }
            }
        }
        catch (Exception ex)
        {
            backupError = ex.GetType().Name + ": " + ex.Message;
        }

        bool safeToWrite = backupError is null && origFormats.All(IsTextish) && backup.Count == origFormats.Length;
        Console.WriteLine($"backup_ok={backupError is null} backup_formats={backup.Count}/{origFormats.Length} safeToWrite={safeToWrite} backupError={backupError ?? "(none)"}");
        if (!safeToWrite)
        {
            Console.WriteLine("RESULT clipboard_read_only=true written=false reason=剪贴板含非纯文本格式或备份不完整，为避免丢失用户剪贴板内容，只做只读验证");
            return 3;
        }

        IntPtr hwnd = IntPtr.Zero; bool listenerAdded = false; bool wrote = false; bool gotUpdate = false; long updateLatency = -1; string readBack = null; bool restored = false;
        const string marker = "OCRB_SPIKE_CLIP_20261219_テスト_12345";
        try
        {
            hwnd = Native.CreateWindowEx(0, "STATIC", "OcrSpikeClipboardListener", 0, 0, 0, 0, 0, Native.HWND_MESSAGE, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            int createErr = Marshal.GetLastWin32Error();
            Console.WriteLine($"CreateWindowEx(message-only) hwnd=0x{hwnd.ToInt64():X} lastError={createErr}");
            if (hwnd != IntPtr.Zero)
            {
                listenerAdded = Native.AddClipboardFormatListener(hwnd);
                Console.WriteLine($"AddClipboardFormatListener => {listenerAdded} lastError={Marshal.GetLastWin32Error()}");
            }

            var sw = Stopwatch.StartNew();
            wrote = Native.WriteClipboardUnicode(marker);
            Console.WriteLine($"SetClipboardData(CF_UNICODETEXT, marker_len={marker.Length}) => {wrote}");
            if (wrote)
            {
                if (listenerAdded)
                {
                    Native.Pump(1500, hwnd, msg =>
                    {
                        if (msg.message == Native.WM_CLIPBOARDUPDATE && !gotUpdate) { gotUpdate = true; updateLatency = sw.ElapsedMilliseconds; }
                    });
                }
                readBack = Native.ReadClipboardUnicode();
                Console.WriteLine($"WM_CLIPBOARDUPDATE received={gotUpdate} latency_ms={updateLatency}");
                Console.WriteLine($"native_readback_equal_marker={readBack == marker} readback_len={readBack?.Length ?? 0}");
                Console.WriteLine($"WinForms Clipboard.ContainsText()={Clipboard.ContainsText()} GetText().Length={Clipboard.GetText().Length} equals_marker={Clipboard.GetText() == marker}");
            }
        }
        catch (Exception ex) { Console.WriteLine("write_test_exception=" + ex.GetType().Name + ": " + ex.Message); }
        finally
        {
            // 无论成功失败都恢复原剪贴板。
            string restoreError = null;
            try
            {
                if (backup.Count == 0)
                {
                    restored = Native.ClearClipboard();
                    restored = restored && !Clipboard.ContainsText();
                }
                else
                {
                    var nd = new DataObject();
                    foreach (var kv in backup)
                    {
                        try { nd.SetData(kv.Key, true, kv.Value); } catch (Exception ex) { restoreError += kv.Key + ": " + ex.Message + "; "; }
                    }
                    Clipboard.SetDataObject(nd, true);
                    Thread.Sleep(80);
                    var checkDto = Clipboard.GetDataObject();
                    var nowFormats = checkDto?.GetFormats(false) ?? Array.Empty<string>();
                    var newText = Clipboard.ContainsText() ? Clipboard.GetText() : null;
                    restored = newText == origText && origFormats.All(f => nowFormats.Contains(f));
                    if (!restored) restoreError += $"restored_formats=[{string.Join(", ", nowFormats)}] orig_formats=[{string.Join(", ", origFormats)}] text_hash_orig={Hash(origText)} text_hash_now={Hash(newText)}; ";
                }
            }
            catch (Exception ex) { restoreError = ex.GetType().Name + ": " + ex.Message; }
            Console.WriteLine($"restore_after_test restored={restored} restoreError={restoreError ?? "(none)"}");
            try { if (listenerAdded) Native.RemoveClipboardFormatListener(hwnd); } catch { }
            try { if (hwnd != IntPtr.Zero) Native.DestroyWindow(hwnd); } catch { }
            Console.WriteLine($"RESULT clipboard_written={wrote} listener_added={listenerAdded} clipboard_update_received={gotUpdate} readback_equal={readBack == marker} restored={restored}");
        }
        return (wrote && readBack == marker && restored) ? 0 : 1;
    }
}

internal sealed class SpikeCardForm : Form
{
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x00000080 | 0x00000008; return cp; } // NOACTIVATE | TOOLWINDOW | TOPMOST
    }

    public SpikeCardForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Color.White;
        DoubleBuffered = true;
        Size = new Size(820, 300);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.Clear(Color.White);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        using var ja = new Font("Yu Gothic", 38, FontStyle.Regular, GraphicsUnit.Pixel);
        using var en = new Font("Arial", 30, FontStyle.Regular, GraphicsUnit.Pixel);
        using var b = new SolidBrush(Color.FromArgb(24, 24, 28));
        g.DrawString("勇者よ、目を覚ませ。", ja, b, 24, 20);
        g.DrawString("ここは始まりの村だ。", ja, b, 24, 84);
        g.DrawString("宿屋で休んでいくかい？", ja, b, 24, 148);
        g.DrawString("Press any key to continue.", en, b, 24, 222);
    }
}

internal static class CaptureSpike
{
    public static int Run(string outDir)
    {
        Directory.CreateDirectory(outDir);
        Console.WriteLine("== 截图原型：自己进程的 NOACTIVATE 置顶测试卡片 → PrintWindow(PW_RENDERFULLCONTENT=2) / CopyFromScreen → OCR ==");
        Console.WriteLine($"screen_count={Screen.AllScreens.Length} dpi_awareness_mode=PerMonitorV2 (tester calls Application.SetHighDpiMode)");
        var wa = Screen.PrimaryScreen.WorkingArea;
        foreach (var s in Screen.AllScreens)
            Console.WriteLine($"screen device={s.DeviceName} bounds={s.Bounds.Left},{s.Bounds.Top},{s.Bounds.Width},{s.Bounds.Height} working={s.WorkingArea.Left},{s.WorkingArea.Top},{s.WorkingArea.Width},{s.WorkingArea.Height} primary={s.Primary}");

        string pwPath = Path.Combine(outDir, "window_printwindow.png");
        string csPath = Path.Combine(outDir, "screen_copyfromscreen.png");
        long pwMs = -1, csMs = -1; bool pwOk = false, csOk = false;
        int x = wa.Left + Math.Max(0, (wa.Width - 820) / 2), y = wa.Top + Math.Max(0, (wa.Height - 300) / 2);
        using (var form = new SpikeCardForm())
        {
            form.Location = new Point(x, y);
            form.Show();
            Application.DoEvents();
            Thread.Sleep(350);
            Application.DoEvents();
            var hwnd = form.Handle;
            Native.GetWindowRect(hwnd, out var r);
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            Console.WriteLine($"test_window hwnd=0x{hwnd.ToInt64():X} rect=({r.Left},{r.Top})-({r.Right},{r.Bottom}) size={w}x{h} getdpi={Native.GetDpiForWindow(hwnd)} active={form.ContainsFocus} visible={form.Visible}");
            try
            {
                var sw = Stopwatch.StartNew();
                using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        var hdc = g.GetHdc();
                        try { pwOk = Native.PrintWindow(hwnd, hdc, 2); if (!pwOk) pwOk = Native.PrintWindow(hwnd, hdc, 0); }
                        finally { g.ReleaseHdc(hdc); }
                    }
                    bmp.Save(pwPath, ImageFormat.Png);
                }
                pwMs = sw.ElapsedMilliseconds;
            }
            catch (Exception ex) { Console.WriteLine("PrintWindow exception: " + ex.GetType().Name + ": " + ex.Message); }
            try
            {
                var sw = Stopwatch.StartNew();
                using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(bmp))
                        g.CopyFromScreen(r.Left, r.Top, 0, 0, new Size(w, h), CopyPixelOperation.SourceCopy);
                    bmp.Save(csPath, ImageFormat.Png);
                }
                csOk = true; csMs = sw.ElapsedMilliseconds;
            }
            catch (Exception ex) { Console.WriteLine("CopyFromScreen exception: " + ex.GetType().Name + ": " + ex.Message); }
            form.Close();
        }
        Application.DoEvents();
        Console.WriteLine($"PrintWindow(PW_RENDERFULLCONTENT=2) => ok={pwOk} ms={pwMs} file={pwPath}");
        Console.WriteLine($"CopyFromScreen => ok={csOk} ms={csMs} file={csPath}");

        var results = new List<object>();
        foreach (var (p, mode) in new[] { (pwPath, "printwindow"), (csPath, "copyfromscreen") })
        {
            if (!File.Exists(p)) continue;
            foreach (var lang in new[] { "ja-JP", "en-US" })
            {
                var engine = OcrCore.TryCreate(lang, out var err);
                if (engine is null) { Console.WriteLine($"[{mode}][{lang}] engine null: {err}"); continue; }
                var bytes = File.ReadAllBytes(p);
                var sw = Stopwatch.StartNew();
                var (res, info) = OcrCore.RecognizePngAsync(bytes, engine).GetAwaiter().GetResult();
                sw.Stop();
                var lines = OcrCore.ToLines(res);
                Console.WriteLine($"[{mode}][{lang}] {sw.ElapsedMilliseconds}ms bitmap={info} lines={lines.Count} words={lines.Sum(l => l.Words.Count)} raw_text=<<<{res.Text}>>>");
                results.Add(new { image = Path.GetFileName(p), lang, ms = sw.ElapsedMilliseconds, bitmap = info, rawText = res.Text, lines });
            }
        }
        File.WriteAllText(Path.Combine(outDir, "capture-ocr.json"), System.Text.Json.JsonSerializer.Serialize(new { printWindowOk = pwOk, printWindowMs = pwMs, copyFromScreenOk = csOk, copyFromScreenMs = csMs, results }, new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        return (pwOk && csOk && File.Exists(pwPath) && File.Exists(csPath)) ? 0 : 1;
    }
}
