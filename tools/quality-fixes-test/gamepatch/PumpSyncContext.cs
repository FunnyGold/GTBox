using System.Collections.Concurrent;
using System.Runtime.ExceptionServices;

namespace GTBox.GamePatchHarness;

/// <summary>
/// 最小单线程“UI 线程”测试桩：专用线程 + 自己的 SynchronizationContext，Post 的回调（await 续体）只能在该线程上执行。
/// 在它上面调用 GamePatch.ImportAsync，可实测：调用返回耗时、心跳最大停顿、属性变更/持久化回调/回滚所在线程。
/// 说明：这是对 WPF Dispatcher 行为的模型化验证，不是启动真实 WPF 窗口；真实 Dispatcher 同样把 await 续体 Post 回 UI 线程。
/// </summary>
public sealed class PumpSyncContext : SynchronizationContext
{
    private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();
    public int UiThreadId { get; private set; }

    public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

    public override void Send(SendOrPostCallback d, object? state)
    {
        if (Environment.CurrentManagedThreadId == UiThreadId) { d(state); return; }
        using var done = new ManualResetEventSlim();
        Exception? error = null;
        Post(_ =>
        {
            try { d(state); }
            catch (Exception ex) { error = ex; }
            finally { done.Set(); }
        }, null);
        done.Wait();
        if (error is not null) ExceptionDispatchInfo.Capture(error).Throw();
    }

    public static T RunOnUiThread<T>(Func<Task<T>> action, out int uiThreadId)
    {
        T result = default!;
        Exception? failure = null;
        var tid = -1;
        var thread = new Thread(() =>
        {
            tid = Thread.CurrentThread.ManagedThreadId;
            var ctx = new PumpSyncContext { UiThreadId = tid };
            SynchronizationContext.SetSynchronizationContext(ctx);
            Task<T>? task = null;
            try { task = action(); }
            catch (Exception ex) { failure = ex; }
            if (task is not null)
            {
                while (!task.IsCompleted)
                {
                    if (ctx._queue.TryTake(out var item, 10)) item.Callback(item.State);
                }
                // 任务完成后排空已排队的心跳/回调，避免后台 Timer 回调遗留在线程池上影响后续计时。
                while (ctx._queue.TryTake(out var item)) item.Callback(item.State);
                try { result = task.GetAwaiter().GetResult(); }
                catch (Exception ex) { failure = ex; }
            }
            SynchronizationContext.SetSynchronizationContext(null);
        });
        thread.IsBackground = true;
        thread.Start();
        thread.Join();
        uiThreadId = tid;
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
        return result;
    }

    public static void RunOnUiThread(Func<Task> action, out int uiThreadId)
        => RunOnUiThread<object?>(async () => { await action(); return null; }, out uiThreadId);
}
