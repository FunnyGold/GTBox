namespace GTBox.Core.Translation;

/// <summary>
/// H5：翻译任务暂停门（纯状态协调，不持有项目/服务引用）。
/// 语义：
///  - 暂停只拦住“尚未开始的新批次”，不取消也不打断在途批次；在途批次（含其内部重试/回退）会完整收尾。
///  - 继续后，等待中的批次按原顺序继续；已完成的批次不会被重新派发（每批任务只执行一次）。
///  - 取消/停止不走本门：调用方直接 Cancel 传给 <see cref="EnterAsync"/> 的 CancellationToken，
///    等待中的批次立即以 OperationCanceledException 退出（不产生任何请求）。
///  - 当处于暂停且所有已放行批次都已收尾（ActiveBatches == 0）时触发一次 <see cref="Drained"/>，
///    供调用方把已译结果落盘。
/// 线程安全：Pause/Resume 可在 UI 线程调用，EnterAsync/Exit 在翻译工作线程调用。
/// </summary>
public sealed class TranslationTaskGate
{
    private readonly object _sync = new();
    private TaskCompletionSource<bool>? _resumeSignal; // 暂停期间非空；“继续”/Reset 时 TrySetResult
    private bool _paused;
    private int _activeBatches;   // 已放行、尚未调用 Exit 的批次数
    private int _waitingBatches;  // 正在 EnterAsync 里等待继续的批次数
    private int _drainedGeneration;

    /// <summary>当前是否处于暂停。</summary>
    public bool IsPaused { get { lock (_sync) return _paused; } }

    /// <summary>已放行但尚未收尾的批次数（暂停时用于提示“等待在途请求收尾”）。</summary>
    public int ActiveBatches { get { lock (_sync) return _activeBatches; } }

    /// <summary>停在暂停门上等待继续的批次数。</summary>
    public int WaitingBatches { get { lock (_sync) return _waitingBatches; } }

    /// <summary>每次进入“暂停且没有在途批次”状态时递增（诊断/自测断言落盘次数）。</summary>
    public int DrainedCount { get { lock (_sync) return _drainedGeneration; } }

    /// <summary>暂停且所有在途批次收尾时触发（在工作线程上同步触发一次；实现方若要做重活请自行切线程）。</summary>
    public event Action? Drained;

    /// <summary>暂停；重复调用无副作用。</summary>
    public void Pause()
    {
        bool fireDrained;
        lock (_sync)
        {
            if (_paused) return;
            _paused = true;
            _resumeSignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            fireDrained = _activeBatches == 0;
        }
        if (fireDrained) RaiseDrained();
    }

    /// <summary>继续；重复调用无副作用。唤醒所有等待批次。</summary>
    public void Resume()
    {
        TaskCompletionSource<bool>? signal;
        lock (_sync)
        {
            if (!_paused) return;
            _paused = false;
            signal = _resumeSignal;
            _resumeSignal = null;
        }
        signal?.TrySetResult(true);
    }

    /// <summary>
    /// 批次（或队列项）开始前调用。未暂停时立即放行并计为在途；暂停时挂起直到继续或取消。
    /// 取消时抛 OperationCanceledException 且不计入在途。
    /// </summary>
    public async Task EnterAsync(CancellationToken ct)
    {
        while (true)
        {
            Task waitTask;
            lock (_sync)
            {
                ct.ThrowIfCancellationRequested();
                if (!_paused)
                {
                    _activeBatches++;
                    return;
                }
                _waitingBatches++;
                waitTask = _resumeSignal!.Task;
            }
            try
            {
                await waitTask.WaitAsync(ct).ConfigureAwait(false);
            }
            finally
            {
                lock (_sync) _waitingBatches--;
            }
        }
    }

    /// <summary>已放行的批次彻底收尾（结果写回/缓存/失败处理结束）后调用；若暂停中且已无在途批次则触发 Drained。</summary>
    public void Exit()
    {
        bool fireDrained;
        lock (_sync)
        {
            if (_activeBatches > 0) _activeBatches--;
            fireDrained = _paused && _activeBatches == 0;
        }
        if (fireDrained) RaiseDrained();
    }

    /// <summary>
    /// 只等待“继续/取消”但不计入在途批次（供队列项之间的暂停点使用）：暂停时挂起，继续或复位后返回；
    /// 取消时抛 OperationCanceledException。
    /// </summary>
    public async Task WaitWhilePausedAsync(CancellationToken ct)
    {
        while (true)
        {
            Task waitTask;
            lock (_sync)
            {
                ct.ThrowIfCancellationRequested();
                if (!_paused) return;
                _waitingBatches++;
                waitTask = _resumeSignal!.Task;
            }
            try
            {
                await waitTask.WaitAsync(ct).ConfigureAwait(false);
            }
            finally
            {
                lock (_sync) _waitingBatches--;
            }
        }
    }

    /// <summary>运行结束/强制复位：解除暂停、唤醒等待者并清零在途计数（不触发 Drained）。</summary>
    public void Reset()
    {
        TaskCompletionSource<bool>? signal;
        lock (_sync)
        {
            _paused = false;
            signal = _resumeSignal;
            _resumeSignal = null;
            _activeBatches = 0;
            _waitingBatches = 0;
        }
        signal?.TrySetResult(true);
    }

    private void RaiseDrained()
    {
        lock (_sync) _drainedGeneration++;
        try { Drained?.Invoke(); }
        catch { /* 落盘回调失败由实现方自己记录；不能把异常抛进翻译工作线程的 finally */ }
    }
}
