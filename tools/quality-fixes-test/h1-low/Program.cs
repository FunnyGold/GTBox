using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using GTBox.App.Views;

namespace H1LowHarness;

/// <summary>
/// H1 低项修复最小夹具：F-33 剪贴板重试策略（ClipboardRetryPolicy）的纯委托测试。
/// 通过反射调用内部策略方法，用抛 COMException(CLIPBRD_E_CANT_OPEN) 的委托模拟剪贴板被占用，
/// 不调用真实 System.Windows.Clipboard，不触碰用户剪贴板/真实数据。
/// F-22/F-30/F-33 的接线由 check-contracts.ps1 做源码契约走查；真实 WPF UI 不在此夹具内。
/// </summary>
internal static class Program
{
    private const int ClipbrdECantOpen = unchecked((int)0x800401D0);
    private static int _pass, _fail;

    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok) _pass++; else _fail++;
        Console.WriteLine((ok ? "[PASS] " : "[FAIL] ") + name + (detail.Length > 0 ? " | " + detail : ""));
    }

    [STAThread]
    private static int Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        Console.WriteLine($"== H1-low F-33 剪贴板重试策略夹具  {DateTime.Now:yyyy-MM-dd HH:mm:ss} ==");
        try
        {
            var asm = typeof(ClipboardTranslateWindow).Assembly;
            var policy = asm.GetType("GTBox.App.Views.ClipboardRetryPolicy", throwOnError: true)!;
            var syncRun = policy.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                .Single(m => m.Name == "Run" && m.IsGenericMethodDefinition).MakeGenericMethod(typeof(string));
            var asyncRun = policy.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
                .Single(m => m.Name == "RunAsync" && m.IsGenericMethodDefinition).MakeGenericMethod(typeof(string));

            // 1) 同步版：模拟前两次 CLIPBRD_E_CANT_OPEN（COMException : ExternalException），第三次成功。
            var calls = 0;
            var busy1 = new COMException("OpenClipboard failed", ClipbrdECantOpen);
            var busy2 = new COMException("OpenClipboard failed", ClipbrdECantOpen);
            Func<string> flaky = () =>
            {
                calls++;
                if (calls == 1) throw busy1;
                if (calls == 2) throw busy2;
                return "copied";
            };
            var sw = Stopwatch.StartNew();
            var res = (string)syncRun.Invoke(null, new object?[] { flaky, 3, 15 })!;
            sw.Stop();
            Check("F-33 同步 Run：CLIPBRD_E_CANT_OPEN 两次后第三次成功（attempts=3），返回原文，含两次重试间隔",
                calls == 3 && res == "copied" && sw.ElapsedMilliseconds >= 20,
                $"calls={calls} result={res} elapsedMs={sw.ElapsedMilliseconds}");

            // 2) 同步版：连续 3 次占用 → 重试耗尽，抛出最后一次原始异常（不是包装异常）。
            var failCalls = 0;
            var third = new COMException("final CLIPBRD_E_CANT_OPEN", ClipbrdECantOpen);
            Func<string> alwaysBusy = () =>
            {
                failCalls++;
                if (failCalls < 3) throw new COMException("busy-" + failCalls, ClipbrdECantOpen);
                throw third;
            };
            try
            {
                _ = syncRun.Invoke(null, new object?[] { alwaysBusy, 3, 5 });
                Check("F-33 同步 Run：3 次占用耗尽后应抛原始异常", false, "未抛异常");
            }
            catch (TargetInvocationException tie)
            {
                Check("F-33 同步 Run：最多重试 3 次，耗尽后抛出最后一次原始 COMException（保留“复制失败：原消息”）",
                    failCalls == 3 && ReferenceEquals(tie.InnerException, third) && tie.InnerException is COMException { ErrorCode: ClipbrdECantOpen },
                    $"calls={failCalls} inner={tie.InnerException?.GetType().Name} hr=0x{(tie.InnerException as ExternalException)?.ErrorCode:X8} msg={tie.InnerException?.Message}");
            }

            // 3) 同步版：非剪贴板占用的异常不重试，立即抛出。
            var nonTransientCalls = 0;
            Func<string> invalidOp = () =>
            {
                nonTransientCalls++;
                throw new InvalidOperationException("non-transient");
            };
            try
            {
                _ = syncRun.Invoke(null, new object?[] { invalidOp, 3, 50 });
                Check("F-33 同步 Run：非 ExternalException 应立即抛出", false, "未抛异常");
            }
            catch (TargetInvocationException tie)
            {
                Check("F-33 同步 Run：非占用类异常（InvalidOperationException）不重试（attempts=1）并保留原异常",
                    nonTransientCalls == 1 && tie.InnerException is InvalidOperationException { Message: "non-transient" },
                    $"calls={nonTransientCalls} inner={tie.InnerException?.GetType().Name}");
            }

            // 4) 同步版：首次即成功，只调用一次。
            var onceCalls = 0;
            Func<string> once = () => { onceCalls++; return "once"; };
            var onceResult = (string)syncRun.Invoke(null, new object?[] { once, 3, 50 })!;
            Check("F-33 同步 Run：无占用时只调用一次（不额外 Sleep/重试）", onceCalls == 1 && onceResult == "once", $"calls={onceCalls} result={onceResult}");

            // 5) 异步版（读取路径 Clipboard.GetText）：前两次占用，第三次成功。
            var asyncCalls = 0;
            Func<string> asyncFlaky = () =>
            {
                asyncCalls++;
                if (asyncCalls < 3) throw new COMException("busy-async-" + asyncCalls, ClipbrdECantOpen);
                return "clipboard-text";
            };
            var asyncTask = (Task<string>)asyncRun.Invoke(null, new object?[] { asyncFlaky, CancellationToken.None, 3, 10 })!;
            var asyncResult = asyncTask.GetAwaiter().GetResult();
            Check("F-33 异步 RunAsync：占用两次后第三次成功返回剪贴板文本（attempts=3）",
                asyncCalls == 3 && asyncResult == "clipboard-text", $"calls={asyncCalls} result={asyncResult}");

            // 6) 异步版：三次占用耗尽，抛最后一次原始异常。
            var asyncFailCalls = 0;
            var asyncThird = new COMException("async-final", ClipbrdECantOpen);
            Func<string> asyncAlwaysBusy = () =>
            {
                asyncFailCalls++;
                if (asyncFailCalls < 3) throw new COMException("busy", ClipbrdECantOpen);
                throw asyncThird;
            };
            try
            {
                var t = (Task<string>)asyncRun.Invoke(null, new object?[] { asyncAlwaysBusy, CancellationToken.None, 3, 5 })!;
                _ = t.GetAwaiter().GetResult();
                Check("F-33 异步 RunAsync：3 次占用耗尽后应抛原始异常", false, "未抛异常");
            }
            catch (COMException ex)
            {
                Check("F-33 异步 RunAsync：最多重试 3 次，耗尽后抛出最后一次原始 COMException（供 UI 显示原错误）",
                    asyncFailCalls == 3 && ReferenceEquals(ex, asyncThird), $"calls={asyncFailCalls} msg={ex.Message}");
            }

            // 7) 异步版：重试间隔可被取消令牌取消（请求代际切换/窗口关闭时不再继续占用剪贴板）。
            var cancelCalls = 0;
            Func<string> cancelAlwaysBusy = () => { cancelCalls++; throw new COMException("busy-cancel", ClipbrdECantOpen); };
            using var cts = new CancellationTokenSource(40);
            var cancelSw = Stopwatch.StartNew();
            try
            {
                var t = (Task<string>)asyncRun.Invoke(null, new object?[] { cancelAlwaysBusy, cts.Token, 3, 500 })!;
                _ = t.GetAwaiter().GetResult();
                Check("F-33 异步 RunAsync：重试等待应响应取消令牌", false, "未抛 OCE");
            }
            catch (OperationCanceledException)
            {
                cancelSw.Stop();
                Check("F-33 异步 RunAsync：等待重试期间取消 → OperationCanceledException，不再继续后续尝试",
                    cancelCalls == 1 && cancelSw.ElapsedMilliseconds < 450, $"calls={cancelCalls} elapsedMs={cancelSw.ElapsedMilliseconds}");
            }

            // 8) 异步版：非占用类异常不重试。
            var asyncOtherCalls = 0;
            Func<string> asyncOther = () => { asyncOtherCalls++; throw new InvalidOperationException("bad format"); };
            try
            {
                var t = (Task<string>)asyncRun.Invoke(null, new object?[] { asyncOther, CancellationToken.None, 3, 50 })!;
                _ = t.GetAwaiter().GetResult();
                Check("F-33 异步 RunAsync：非 ExternalException 应立即抛出", false, "未抛异常");
            }
            catch (InvalidOperationException ex)
            {
                Check("F-33 异步 RunAsync：非占用类异常不重试（attempts=1）并保留原异常",
                    asyncOtherCalls == 1 && ex.Message == "bad format", $"calls={asyncOtherCalls} msg={ex.Message}");
            }
        }
        catch (Exception ex)
        {
            _fail++;
            Console.WriteLine("[FATAL] " + ex);
        }

        Console.WriteLine($"\n汇总：通过 {_pass} / {_pass + _fail}，失败 {_fail}");
        try { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "results.txt"), $"pass={_pass} fail={_fail} {DateTime.Now:yyyy-MM-dd HH:mm:ss}\n", new UTF8Encoding(false)); } catch { }
        return _fail == 0 ? 0 : 1;
    }
}
