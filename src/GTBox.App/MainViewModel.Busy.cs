using System.Threading;

namespace GTBox.App;

/// <summary>
/// 全局忙碌状态的所有权管理。
/// 每个操作通过 <see cref="AcquireBusy"/> 获取一个独立令牌（可重入），Dispose 只释放自己的令牌；
/// 只有最后一个持有者释放时 Busy 才归零，避免一个操作结束把另一个仍在运行的操作清零。
/// 旧的直接 <c>Busy = true/false</c> 调用仍兼容：true 入栈一个匿名 legacy 计数，false 出栈一个，
/// false 永远不会释放租约持有的 Busy；同一旧操作重复 true/false 也不会覆盖其它持有者。
/// </summary>
public sealed partial class MainViewModel
{
    private readonly object _busySync = new();
    private readonly Dictionary<long, string> _busyLeases = new();
    private long _nextBusyLeaseId;
    private int _legacyBusyDepth;

    private bool IsBusyCore => _busyLeases.Count > 0 || _legacyBusyDepth > 0;

    /// <summary>当前持有租约的操作名快照（诊断/自测用，不含旧式匿名计数）。</summary>
    public IReadOnlyList<string> BusyOwners
    {
        get { lock (_busySync) return _busyLeases.Values.ToArray(); }
    }

    /// <summary>旧式 Busy=true/false 的未配对入栈数（诊断/自测用）。</summary>
    public int LegacyBusyDepth
    {
        get { lock (_busySync) return _legacyBusyDepth; }
    }

    /// <summary>
    /// 全局忙碌：任意租约或旧式计数持有即为 true。
    /// setter 仅兼容旧路径：true 入栈一个匿名持有，false 出栈一个；存在租约时 false 不会把 Busy 清零。
    /// </summary>
    public bool Busy
    {
        get { lock (_busySync) return IsBusyCore; }
        set
        {
            if (value) AcquireLegacyBusy();
            else ReleaseLegacyBusy();
        }
    }

    public bool NotBusy => !Busy;

    /// <summary>进度还是 0 的时候让进度条跑动画，别让人以为卡死。</summary>
    public bool ProgressIndeterminate => Busy && _progressPercent < 0.5;

    /// <summary>
    /// 获取一个具名忙碌租约。可重入：重复/嵌套获取得到不同令牌，需各自 Dispose。
    /// Dispose 幂等，只释放本次令牌，不影响其它租约或旧式 Busy 持有。
    /// </summary>
    public IDisposable AcquireBusy(string owner)
    {
        var name = string.IsNullOrWhiteSpace(owner) ? "未命名操作" : owner.Trim();
        bool activated;
        long leaseId;
        lock (_busySync)
        {
            activated = !IsBusyCore;
            leaseId = ++_nextBusyLeaseId;
            _busyLeases.Add(leaseId, name);
        }
        if (activated) OnBusyLeaseStateChanged(true);
        return new BusyLease(this, leaseId);
    }

    private void ReleaseBusyLease(long leaseId)
    {
        bool deactivated;
        lock (_busySync)
        {
            if (!_busyLeases.Remove(leaseId)) return; // 重复 Dispose：无操作，不误放别人的令牌
            deactivated = !IsBusyCore;
        }
        if (deactivated) OnBusyLeaseStateChanged(false);
    }

    private void AcquireLegacyBusy()
    {
        bool activated;
        lock (_busySync)
        {
            activated = !IsBusyCore;
            _legacyBusyDepth++;
        }
        if (activated) OnBusyLeaseStateChanged(true);
    }

    private void ReleaseLegacyBusy()
    {
        bool deactivated;
        lock (_busySync)
        {
            if (_legacyBusyDepth == 0) return; // 未持有旧式计数：绝不清掉租约或其它旧式持有
            _legacyBusyDepth--;
            deactivated = !IsBusyCore;
        }
        if (deactivated) OnBusyLeaseStateChanged(false);
    }

    /// <summary>
    /// 只在 Busy 布尔值翻转（0 ↔ 非 0）时触发一次通知/命令刷新。
    /// 计数内部增减不改变 Busy 的可见值，无需重复刷新；最后一次 Active→false 统一收起 UI 状态。
    /// </summary>
    private void OnBusyLeaseStateChanged(bool active)
    {
        OnPropertyChanged(nameof(Busy));
        OnPropertyChanged(nameof(NotBusy));
        RefreshCommands();
        OnPropertyChanged(nameof(ProgressIndeterminate));
        if (active)
        {
            StartBusyHeartbeat();
            return;
        }

        StopBusyHeartbeat();
        // 最后一个持有者释放时统一收起全局进度展示（此时 Busy 已为 false）。
        // 各租约方法结束时无需各自清 BusyText/ProgressPercent，避免仍在忙碌的其它持有者被覆盖。
        if (_busyText.Length > 0) BusyText = "";
        if (Math.Abs(_progressPercent) > 0.0001) ProgressPercent = 0;
    }

    /// <summary>租约令牌：引用置空保证 Dispose 幂等且不持有 ViewModel 造成泄漏。</summary>
    private sealed class BusyLease : IDisposable
    {
        private MainViewModel? _owner;
        private readonly long _id;

        public BusyLease(MainViewModel owner, long id)
        {
            _owner = owner;
            _id = id;
        }

        public void Dispose()
        {
            var owner = Interlocked.Exchange(ref _owner, null);
            owner?.ReleaseBusyLease(_id);
        }
    }
}
