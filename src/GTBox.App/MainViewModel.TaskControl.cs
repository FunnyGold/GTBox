using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using GTBox.Core;
using GTBox.Core.Assets;
using GTBox.Core.Maps;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>
/// H5：翻译任务暂停/继续 + 开跑前费用/时长预估（全部新增在 partial 本文件，主类只插了少量接线行）。
/// 公开绑定面（供主代理 UI 使用）：
///   命令：TogglePauseTranslationCommand（运行中可暂停 ⇄ 暂停后可继续，同一命令）、EstimateTranslationCommand
///   状态：IsTranslationPaused / IsTranslationTaskRunning / CanPauseTranslation / CanResumeTranslation / TranslationTaskStateText
///   预估：TranslationEstimateText（一行）、TranslationEstimateDetailText（多行含不确定性）、LastTranslationEstimate（结构化）、
///         EstimateTranslationAsync(scope?)（只读计算，不调用模型/不改项目与设置）
/// 与 H4 的关系：暂停只挂起“尚未发出的新批”，不碰 _cts，也不绕过 UsageLedger/BudgetStopped/ProviderFallback；
/// 预算已达时 ResumeTranslation 拒绝继续并提示原因；预算在暂停期间被其它途径耗尽时，恢复后的服务层预检仍会熔断。
/// </summary>
public sealed partial class MainViewModel
{
    private readonly object _taskControlSync = new();
    private TranslationTaskGate? _taskGate;
    private TranslationService? _taskControlService;
    private TranslationProject? _taskControlProject;
    private bool _taskControlQueueMode;
    private bool _taskControlRunActive;
    // F-20：非翻译但不可中断的在途步骤（读取项目、回写）计数与阶段标签。
    // 它们复用暂停门的 EnterAsync/Exit 名额，使暂停请求等到步骤真正收尾才显示“已暂停”并触发 Drained 落盘。
    private int _taskControlInFlightSteps;
    private string? _taskControlInFlightStepLabel;
    private volatile bool _lastPauseSaved;
    private int _pauseSaveCount;
    private int _pauseSaveFailures;
    private Task? _lastPauseSaveTask;
    private readonly List<Task> _pauseSaveTasks = new();
    private double? _lastObservedAvgRequestMs;

    private RelayCommand? _togglePauseTranslationCommand;
    private AsyncRelayCommand? _estimateTranslationCommand;

    private TranslationEstimate? _lastTranslationEstimate;
    private string _translationEstimateText = "估算中…（正在后台计算预估，不调用模型）";
    private string _translationEstimateDetail = "估算中…（正在后台计算预估：只读本地计算，不调用模型、不修改项目/设置/用量账本；结果非报价）";
    private string _translationEstimateSignature = "";
    private string? _estimateScope;
    private readonly object _estimateSync = new();
    private int _estimateGeneration;
    private int _estimateRefreshRunning;
    private int _estimateRefreshPending;
    private long _estimateLastRefreshStart;

    private void EnsureTaskControlInitialized()
    {
        if (_togglePauseTranslationCommand is not null) return;
        _togglePauseTranslationCommand = new RelayCommand(() => TogglePauseTranslation(), () => CanPauseTranslation || CanResumeTranslation);
        _estimateTranslationCommand = new AsyncRelayCommand(EstimateTranslationFromCommandAsync, () => Project is not null);
    }

    // ───────────── 公开命令 ─────────────

    /// <summary>暂停 ⇄ 继续（同一命令；运行中且未暂停 = 暂停，暂停中 = 继续）。</summary>
    public RelayCommand TogglePauseTranslationCommand
    {
        get { EnsureTaskControlInitialized(); return _togglePauseTranslationCommand!; }
    }

    /// <summary>刷新开跑前预估（只读本地计算，不调用模型/不改设置）。</summary>
    public AsyncRelayCommand EstimateTranslationCommand
    {
        get { EnsureTaskControlInitialized(); return _estimateTranslationCommand!; }
    }

    // ───────────── 公开状态属性 ─────────────

    /// <summary>当前是否有受控的翻译任务（单项目翻译或队列执行）正在运行（取消中不算）。</summary>
    public bool IsTranslationTaskRunning => _taskGate is not null && _cts is { IsCancellationRequested: false };

    /// <summary>任务是否处于暂停态（暂停门已关闭；在途批次可能仍在收尾）。</summary>
    public bool IsTranslationPaused => _taskGate is not null && _taskGate.IsPaused;

    /// <summary>别名（便于 XAML 绑定）。</summary>
    public bool TranslationPaused => IsTranslationPaused;

    /// <summary>现在可以请求暂停：任务运行中、尚未暂停、未在停止。</summary>
    public bool CanPauseTranslation => IsTranslationTaskRunning && !_taskGate!.IsPaused;

    /// <summary>现在点“继续”有效：任务运行中且处于暂停态（预算已达时点击会被拒绝并提示原因）。</summary>
    public bool CanResumeTranslation => IsTranslationTaskRunning && _taskGate!.IsPaused;

    public bool CanPause => CanPauseTranslation;
    public bool CanResume => CanResumeTranslation;

    /// <summary>任务状态文案（空闲 / 翻译进行中 / 正在暂停：等待 N 个在途请求收尾… / 已暂停（已译结果已保存） / 已达预算无法继续 / 正在停止…）。</summary>
    public string TranslationTaskStateText => ComputeTaskStateText();

    /// <summary>暂停落盘成功次数（诊断/自测；暂停后等待在途收尾时由后台保存回调递增）。</summary>
    public int TranslationPauseSaveCount => Volatile.Read(ref _pauseSaveCount);

    /// <summary>暂停落盘失败次数（诊断/自测；失败只记日志，不把暂停变成取消，继续/停止时服务仍会再次保存）。</summary>
    public int TranslationPauseSaveFailures => Volatile.Read(ref _pauseSaveFailures);

    /// <summary>最近一次暂停触发的保存任务（自测可 await；可能为 null）。</summary>
    public Task? TranslationPauseSaveTask { get { lock (_taskControlSync) return _lastPauseSaveTask; } }

    // ───────────── 暂停/继续实现 ─────────────

    /// <summary>由 MainViewModel.RunTranslationAsync / StartQueueAsync 在创建 service 后调用（接线行）。</summary>
    private void BeginTaskControl(TranslationService service, TranslationProject? project)
    {
        EnsureTaskControlInitialized();
        var previous = _taskGate;
        if (previous is not null)
        {
            previous.Drained -= OnTaskGateDrained;
            previous.Reset();
        }
        var gate = new TranslationTaskGate();
        gate.Drained += OnTaskGateDrained;
        lock (_taskControlSync)
        {
            _taskGate = gate;
            _taskControlService = service;
            _taskControlProject = project;
            _taskControlQueueMode = project is null;
            _taskControlRunActive = false;
            _lastPauseSaved = false;
            _lastPauseSaveTask = null;
            _pauseSaveTasks.Clear();
            _lastObservedAvgRequestMs = null;
        }
        lock (_estimateSync) _estimateGeneration++;
        // 每个批次真正发请求前经过暂停门；批彻底收尾（结果/缓存写完）后 Exit 记账。
        service.BeforeBatchAsync = TaskControlBeforeBatchAsync;
        service.AfterBatch = () => gate.Exit();
        NotifyTaskControlStateChanged();
    }

    /// <summary>队列循环每项开始前调用：把当前项的项目交给暂停落盘回调（单项目翻译在 BeginTaskControl 已传）。</summary>
    private void SetTaskControlProject(TranslationProject project)
    {
        lock (_taskControlSync)
        {
            _taskControlProject = project;
            _taskControlRunActive = false;
        }
    }

    /// <summary>队列 foreach 顶部调用：暂停时在这里等（不计在途批次），取消立即抛 OCE。</summary>
    private async Task WaitTaskControlGateAsync(CancellationToken ct)
    {
        var gate = _taskGate;
        if (gate is null) return;
        lock (_taskControlSync) _taskControlRunActive = false;
        await gate.WaitWhilePausedAsync(ct).ConfigureAwait(false);
    }

    /// <summary>
    /// F-20：把不可中断的非翻译步骤（读取项目、回写）包成暂停门在途步骤。
    /// 未暂停时进入即占用一个在途名额；若此刻已暂停（或并发暂停请求先到），则在 EnterAsync 挂起，不执行该步骤。
    /// 步骤完整收尾后释放名额：若暂停中且这是最后一个在途项，由 gate.Exit 触发 Drained 落盘；
    /// 不取消也不强行中断磁盘读写。取消（停止）沿用同一 CancellationToken，只取消尚未放行的等待。
    /// </summary>
    private async Task<T> RunTaskControlInFlightStepAsync<T>(string stepLabel, Func<Task<T>> action, CancellationToken ct, Action<T>? completed = null)
    {
        var gate = _taskGate;
        if (gate is null) return await action().ConfigureAwait(true);
        await gate.EnterAsync(ct).ConfigureAwait(true);
        lock (_taskControlSync)
        {
            _taskControlInFlightSteps++;
            _taskControlInFlightStepLabel = stepLabel;
            _taskControlRunActive = true;
        }
        NotifyTaskControlStateChanged();
        try
        {
            var result = await action().ConfigureAwait(true);
            completed?.Invoke(result);
            return result;
        }
        finally
        {
            lock (_taskControlSync)
            {
                if (_taskControlInFlightSteps > 0) _taskControlInFlightSteps--;
                if (_taskControlInFlightSteps == 0) _taskControlInFlightStepLabel = null;
            }
            // 暂停中且所有在途项（批次/步骤）都已收尾：Exit 触发 Drained，把当前项目落盘。
            gate.Exit();
            NotifyTaskControlStateChanged();
        }
    }

    /// <summary>F-20：当前正在收尾的不可中断步骤标签（无则 null），供状态文案绑定实际阶段。</summary>
    private string? GetTaskControlInFlightStepLabel()
    {
        lock (_taskControlSync) return _taskControlInFlightSteps > 0 ? _taskControlInFlightStepLabel : null;
    }

    /// <summary>TranslationService.BeforeBatchAsync 钩子：暂停时挂起；放行后计为在途批次。</summary>
    private async Task TaskControlBeforeBatchAsync(CancellationToken ct)
    {
        var gate = _taskGate;
        if (gate is null) return;
        await gate.EnterAsync(ct).ConfigureAwait(false);
        lock (_taskControlSync) _taskControlRunActive = true;
    }

    /// <summary>暂停且所有在途批次收尾后（TranslationTaskGate.Drained）在工作线程触发：把已译结果落盘。</summary>
    private void OnTaskGateDrained()
    {
        lock (_taskControlSync)
        {
            var project = _taskControlProject;
            if (project is null || !_taskControlRunActive || _taskGate is null) return;
            var task = Task.Run(() =>
            {
                bool ok = false;
                try { ok = RequestTranslationSave(project, Cache, "paused"); }
                catch (Exception ex) { Log.Warn("暂停时保存已译结果异常：" + ex.Message); }
                if (ok)
                {
                    _lastPauseSaved = true;
                    Interlocked.Increment(ref _pauseSaveCount);
                }
                else
                {
                    Interlocked.Increment(ref _pauseSaveFailures);
                    Log.Warn("暂停时保存已译结果失败：项目暂未落盘（继续/停止时翻译服务仍会再次保存）");
                }
                NotifyTaskControlStateChanged();
            });
            // H5/F-21：在锁内登记，避免结束清理与 Drained 回调竞态漏等。
            _lastPauseSaveTask = task;
            _pauseSaveTasks.Add(task);
        }
    }

    /// <summary>
    /// 由 RunTranslationAsync / StartQueueAsync 的 finally 首行 await 调用：复位暂停门与状态（不改变已保存结果），
    /// H5/F-21：先摘下暂停门并等所有已调度的暂停落盘任务真正结束，再让 finally 继续做最终保存/释放 CTS，避免时序竞态。
    /// </summary>
    private async Task EndTaskControlAsync()
    {
        TranslationTaskGate? gate;
        TranslationService? service;
        Task[] pendingSaves;
        lock (_taskControlSync)
        {
            gate = _taskGate;
            service = _taskControlService;
            _taskControlRunActive = false;
            pendingSaves = _pauseSaveTasks.ToArray();
            _pauseSaveTasks.Clear();
            _taskGate = null;
            _taskControlService = null;
            _taskControlProject = null;
            _taskControlQueueMode = false;
        }
        if (gate is not null)
        {
            gate.Drained -= OnTaskGateDrained;
            gate.Reset();
        }
        if (service is not null)
        {
            try
            {
                var timings = service.ChunkTimings;
                if (timings.Count > 0) _lastObservedAvgRequestMs = timings.Average(x => (double)x.Ms);
            }
            catch { }
            service.BeforeBatchAsync = null;
            service.AfterBatch = null;
        }
        _lastPauseSaved = false;
        lock (_estimateSync)
        {
            _estimateGeneration++;
            _translationEstimateSignature = "";
        }
        NotifyTaskControlStateChanged();
        OnPropertyChanged(nameof(TranslationEstimateText));
        OnPropertyChanged(nameof(TranslationEstimateDetailText));
        OnPropertyChanged(nameof(LastTranslationEstimate));
        if (pendingSaves.Length > 0)
        {
            try { await Task.WhenAll(pendingSaves).ConfigureAwait(true); }
            catch (Exception ex) { Log.Warn("等待暂停保存任务结束异常：" + ex.Message); }
        }
    }

    /// <summary>由 MainViewModel.Stop() 首行调用：立即取消（释放暂停门上等待者），再刷新状态文案。</summary>
    private void OnTaskControlStopRequested()
    {
        try { _cts?.Cancel(); } catch { }
        try { _glossaryCts?.Cancel(); } catch { }
        _lastPauseSaved = false;
        NotifyTaskControlStateChanged();
    }

    /// <summary>暂停当前翻译/队列任务：在途批次继续收尾，之后不再发起新批/新项；已译结果收尾后自动落盘。</summary>
    public void PauseTranslation()
    {
        var gate = _taskGate;
        if (gate is null || gate.IsPaused || _cts is { IsCancellationRequested: true }) return;
        _lastPauseSaved = false;
        gate.Pause(); // 若当前没有在途批次会同步触发 Drained（安排后台落盘）
        var stepLabel = gate.ActiveBatches > 0 ? GetTaskControlInFlightStepLabel() : null;
        StatusText = stepLabel is not null
            ? $"正在暂停：正在完成当前{stepLabel}，完成后暂停…"
            : "正在暂停：等待在途请求收尾…";
        NotifyTaskControlStateChanged();
    }

    /// <summary>继续已暂停的任务：预算已达时拒绝继续（任务保持暂停）并提示原因；否则放行等待中的批次。</summary>
    public void ResumeTranslation()
    {
        var gate = _taskGate;
        if (gate is null || !gate.IsPaused || _cts is { IsCancellationRequested: true }) return;
        var runTokens = _taskControlService?.RunTotalTokens ?? 0;
        if (UsageLedger.IsBudgetReached(Settings, runTokens))
        {
            var cumulative = UsageLedger.CumulativeTokens(Settings, runTokens);
            StatusText = "已达 token 预算上限，无法继续（任务保持暂停）";
            Ui.Info($"累计 token 已达到预算上限（{cumulative:N0} / {Settings.UsageBudgetTokens:N0}），已阻止继续翻译：任务保持暂停，不会发起新批。\n请到「设置」页提高预算上限或清零累计后再点「继续」；也可以点「停止」结束本次任务（已译部分会保存）。");
            NotifyTaskControlStateChanged();
            return;
        }
        _lastPauseSaved = false;
        gate.Resume();
        StatusText = _taskControlQueueMode ? "队列已继续…" : "已继续翻译…";
        NotifyTaskControlStateChanged();
    }

    /// <summary>暂停 ⇄ 继续（命令入口）。</summary>
    public void TogglePauseTranslation()
    {
        var gate = _taskGate;
        if (gate is null) return;
        if (gate.IsPaused) ResumeTranslation();
        else PauseTranslation();
    }

    private string ComputeTaskStateText()
    {
        var gate = _taskGate;
        if (gate is null) return "空闲";
        if (_cts is { IsCancellationRequested: true }) return "正在停止…";
        var prefix = _taskControlQueueMode ? "队列" : "翻译";
        if (!gate.IsPaused) return $"{prefix}进行中";
        // F-20：暂停落在不可中断的读项目/回写步骤上时，实际仍在收尾；不得提前显示“已暂停”。
        var inFlightStep = gate.ActiveBatches > 0 ? GetTaskControlInFlightStepLabel() : null;
        if (inFlightStep is not null)
            return $"{prefix}正在暂停：正在完成当前{inFlightStep}，完成后暂停…";
        var runTokens = _taskControlService?.RunTotalTokens ?? 0;
        if (UsageLedger.IsBudgetReached(Settings, runTokens))
            return $"{prefix}已暂停：累计 token 已达预算上限，无法继续（请提高预算/清零累计，或停止任务）";
        if (gate.ActiveBatches > 0) return $"{prefix}正在暂停：等待 {gate.ActiveBatches} 个在途请求收尾…";
        return _lastPauseSaved ? $"{prefix}已暂停（在途请求已收尾，已译结果已保存）" : $"{prefix}已暂停（在途请求已收尾）";
    }

    private void NotifyTaskControlStateChanged()
    {
        var app = System.Windows.Application.Current;
        if (app is not null && !app.Dispatcher.CheckAccess())
        {
            app.Dispatcher.BeginInvoke(new Action(NotifyTaskControlStateChanged));
            return;
        }
        OnPropertyChanged(nameof(IsTranslationPaused));
        OnPropertyChanged(nameof(TranslationPaused));
        OnPropertyChanged(nameof(IsTranslationTaskRunning));
        OnPropertyChanged(nameof(CanPauseTranslation));
        OnPropertyChanged(nameof(CanResumeTranslation));
        OnPropertyChanged(nameof(CanPause));
        OnPropertyChanged(nameof(CanResume));
        OnPropertyChanged(nameof(TranslationTaskStateText));
        RefreshCommands();
    }

    // ───────────── 开跑前预估 ─────────────

    /// <summary>
    /// 一行预估文本（供确认弹窗/状态栏直接绑定）。H5/F-19：getter 只读最近缓存（初始为“估算中…”），
    /// 发现缓存缺失/可能过期时仅安排后台防抖刷新并立即返回，不在 UI 线程同步全量枚举/分块。
    /// </summary>
    public string TranslationEstimateText
    {
        get { EnsureTaskControlEstimate(); lock (_estimateSync) return _translationEstimateText; }
    }

    /// <summary>多行预估明细（含假设与不确定性）。</summary>
    public string TranslationEstimateDetailText
    {
        get { EnsureTaskControlEstimate(); lock (_estimateSync) return _translationEstimateDetail; }
    }

    /// <summary>一行预估文本的别名。</summary>
    public string TranslationEstimateSummary => TranslationEstimateText;

    /// <summary>最近一次预估的结构化结果（含 tokens/费用是否已知/耗时/预算状态/不确定性说明）。</summary>
    public TranslationEstimate? LastTranslationEstimate
    {
        get { EnsureTaskControlEstimate(); lock (_estimateSync) return _lastTranslationEstimate; }
    }

    /// <summary>
    /// 预估开跑前的请求数/tokens/费用/耗时。纯只读本地计算（不调用模型、不产生费用、不修改项目/设置/用量账本）。
    /// scope：null/"all"/"translate"/"pending" = 全部未翻译（按当前上下文范围）；"map"/"currentMap" = 当前选中地图；
    /// "wholePack"/"whole-pack"/"file"/"pack" = 整包翻译（强制 file 上下文范围）。
    /// </summary>
    public async Task<TranslationEstimate> EstimateTranslationAsync(string? scope = null)
    {
        EnsureTaskControlInitialized();
        int gen;
        lock (_estimateSync)
        {
            gen = ++_estimateGeneration;
            _estimateScope = scope;
            _estimateLastRefreshStart = Environment.TickCount64;
        }
        // H5/F-19：全量枚举/分块/TM+缓存预查放到后台线程；await 默认回到调用方上下文（WPF/测试 Dispatcher）。
        var result = await Task.Run(() =>
        {
            var e = ComputeTranslationEstimate(scope, out _);
            var sig = BuildEstimateSignature(scope);
            return (Estimate: e, Signature: sig);
        }).ConfigureAwait(true);
        CommitEstimate(scope, gen, result.Estimate, result.Signature, force: true);
        return result.Estimate;
    }

    /// <summary>同步刷新当前 scope 的预估并返回结构化结果（只读；计算在后台线程执行，避免在 UI 线程阻塞枚举）。</summary>
    public TranslationEstimate RefreshTranslationEstimate(string? scope = null)
    {
        EnsureTaskControlInitialized();
        int gen;
        lock (_estimateSync)
        {
            gen = ++_estimateGeneration;
            _estimateScope = scope;
        }
        var result = Task.Run(() =>
        {
            var e = ComputeTranslationEstimate(scope, out _);
            var sig = BuildEstimateSignature(scope);
            return (Estimate: e, Signature: sig);
        }).GetAwaiter().GetResult();
        CommitEstimate(scope, gen, result.Estimate, result.Signature, force: true);
        return result.Estimate;
    }

    private async Task EstimateTranslationFromCommandAsync()
    {
        var e = await EstimateTranslationAsync(_estimateScope).ConfigureAwait(true);
        // 状态栏只放一行简短提示，不覆盖正在运行的任务文案。
        if (!Busy) StatusText = e.SummaryText;
    }

    private void EnsureTaskControlEstimate()
    {
        EnsureTaskControlInitialized();
        ScheduleEstimateRefresh();
    }

    /// <summary>
    /// H5/F-19：getter 只触发防抖后台刷新（同一时刻最多一个；若刷新进行中又有 getter 读取，结束后补跑一次），
    /// 不在这里做任何全量计算。getter 读取本身零枚举，UI 线程不再被全量分块阻塞。
    /// </summary>
    private void ScheduleEstimateRefresh()
    {
        string? scope;
        int gen;
        bool initial;
        var now = Environment.TickCount64;
        lock (_estimateSync)
        {
            if (Volatile.Read(ref _estimateRefreshRunning) != 0)
            {
                _estimateRefreshPending = 1;
                return;
            }
            if (Interlocked.Exchange(ref _estimateRefreshRunning, 1) != 0)
            {
                _estimateRefreshPending = 1;
                return;
            }
            _estimateRefreshPending = 0;
            _estimateLastRefreshStart = now;
            scope = _estimateScope;
            gen = _estimateGeneration;
            initial = _lastTranslationEstimate is null;
        }
        _ = Task.Run(async () =>
        {
            try
            {
                // 防抖：初始占位尽快出结果；已有缓存时合并短时间内的连续绑定读取/筛选切换。
                await Task.Delay(initial ? 60 : 300).ConfigureAwait(false);
                var estimate = ComputeTranslationEstimate(scope, out _);
                var sig = BuildEstimateSignature(scope);
                CommitEstimate(scope, gen, estimate, sig, force: false);
            }
            catch (Exception ex) { Log.Warn("后台刷新翻译预估失败：" + ex.Message); }
            finally
            {
                Interlocked.Exchange(ref _estimateRefreshRunning, 0);
                bool rerun;
                lock (_estimateSync)
                {
                    rerun = _estimateRefreshPending != 0;
                    _estimateRefreshPending = 0;
                }
                // 计算期间若 Project/设置又触发了 getter（例如加载完成后的 RefreshCommands），结束后补跑一次。
                if (rerun) ScheduleEstimateRefresh();
            }
        });
    }

    private void CommitEstimate(string? scope, int generation, TranslationEstimate estimate, string signature, bool force)
    {
        bool changed;
        lock (_estimateSync)
        {
            if (generation != _estimateGeneration) return; // 已有更新请求（显式刷新/任务结束复位）：丢弃过期结果
            if (!string.Equals(scope ?? "", _estimateScope ?? "", StringComparison.Ordinal)) return;
            changed = force || _lastTranslationEstimate is null
                || !string.Equals(signature, _translationEstimateSignature, StringComparison.Ordinal);
            _lastTranslationEstimate = estimate;
            _translationEstimateText = estimate.SummaryText;
            _translationEstimateDetail = estimate.DetailText;
            _translationEstimateSignature = signature;
            _estimateLastRefreshStart = Environment.TickCount64;
        }
        if (changed) RaiseEstimateChanged();
    }

    private void RaiseEstimateChanged()
    {
        void Raise()
        {
            OnPropertyChanged(nameof(TranslationEstimateText));
            OnPropertyChanged(nameof(TranslationEstimateDetailText));
            OnPropertyChanged(nameof(TranslationEstimateSummary));
            OnPropertyChanged(nameof(LastTranslationEstimate));
        }
        var app = System.Windows.Application.Current;
        if (app is not null && !app.Dispatcher.CheckAccess())
        {
            app.Dispatcher.BeginInvoke(new Action(Raise));
            return;
        }
        var dispatcher = _uiDispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(new Action(Raise));
            return;
        }
        Raise();
    }

    private TranslationEstimate ComputeTranslationEstimate(string? scope, out string label)
    {
        var key = (scope ?? "").Trim().ToLowerInvariant();
        Func<Segment, bool> selector;
        var contextScope = Settings.ContextScope ?? "off";
        if (key is "map" or "currentmap" or "current-map")
        {
            var map = SelectedMap;
            if (map is null)
            {
                selector = _ => false;
                label = "当前地图（未选择）";
            }
            else
            {
                var file = MapCatalog.FileNameOf(map.Id);
                selector = s => IsPending(s, RetryFailed) && s.File.EndsWith(file, StringComparison.OrdinalIgnoreCase);
                label = $"地图 {map.Id}：{map.Name}";
            }
        }
        else if (key is "wholepack" or "whole-pack" or "pack" or "file")
        {
            selector = s => IsPending(s, RetryFailed);
            contextScope = "file";
            label = "整包翻译（file 范围）";
        }
        else
        {
            selector = s => IsPending(s, RetryFailed);
            label = "全部未翻译";
        }
        // H5/F-14：传入真实 TM 库/机翻缓存/术语表，按当前项目 GameId+语言对与缓存签名预测命中并扣除。
        return TranslationEstimator.Estimate(Project, Settings, selector, contextScope, _lastObservedAvgRequestMs, label,
            Cache, Glossary, TranslationMemoryStore.Shared);
    }

    /// <summary>预估缓存指纹：项目/待译集合/主引擎与单价/批量与上下文/并发重试/预算/历史 usage/实测耗时 任一变化即重算。</summary>
    private string BuildEstimateSignature(string? scope)
    {
        var ps = Settings.Providers.FirstOrDefault(x => string.Equals(x.Id, Settings.ProviderId, StringComparison.OrdinalIgnoreCase));
        int pending = 0;
        long chars = 0;
        int hash = 17;
        if (Project is not null)
        {
            foreach (var s in Project.Segments)
            {
                if (!IsPending(s, RetryFailed)) continue;
                pending++;
                chars += s.Original.Length;
                unchecked { hash = hash * 31 + s.Original.Length; }
            }
        }
        var mapId = SelectedMap?.Id ?? -1;
        var tmStamp = "";
        try
        {
            var tmPath = TranslationMemoryStore.Shared.FilePath;
            var fi = new FileInfo(tmPath);
            tmStamp = fi.Exists ? $"{fi.LastWriteTimeUtc.Ticks}:{fi.Length}" : "none";
        }
        catch { }
        return string.Join("|",
            (scope ?? "").Trim().ToLowerInvariant(), Project?.GameId ?? "", Project?.Revision ?? -1,
            pending.ToString(), chars.ToString(), hash.ToString(), mapId.ToString(), RetryFailed.ToString(),
            Settings.ProviderId ?? "", ps?.Model ?? "", ps?.BaseUrl ?? "",
            (ps?.PromptPricePerMillion ?? 0).ToString("R", CultureInfo.InvariantCulture),
            (ps?.CompletionPricePerMillion ?? 0).ToString("R", CultureInfo.InvariantCulture),
            ps?.MaxCharsPerRequest ?? 0, ps?.RequestsPerSecond ?? 0, Settings.BatchOverride, Settings.Concurrency, Settings.RetryCount,
            Settings.ContextScope ?? "", Settings.UseGlossary, Settings.CacheEnabled, Settings.ProtectControlCodes,
            Settings.UsageBudgetTokens, Settings.UsagePromptTokensTotal, Settings.UsageCompletionTokensTotal, Settings.UsageRequestsTotal,
            _lastObservedAvgRequestMs?.ToString("R", CultureInfo.InvariantCulture) ?? "",
            Cache.Count.ToString(CultureInfo.InvariantCulture), TranslationMemoryStore.Shared.Enabled.ToString(),
            tmStamp, Settings.SourceLang ?? "", Settings.TargetLang ?? "", Settings.FallbackAllowPaidProviders.ToString(),
            string.Join(",", Settings.FallbackProviderIds ?? new List<string>()));
    }
}
