using System.Globalization;
using System.Runtime.CompilerServices;
using GTBox.Core;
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
    private volatile bool _lastPauseSaved;
    private int _pauseSaveCount;
    private int _pauseSaveFailures;
    private Task? _lastPauseSaveTask;
    private double? _lastObservedAvgRequestMs;

    private RelayCommand? _togglePauseTranslationCommand;
    private AsyncRelayCommand? _estimateTranslationCommand;

    private TranslationEstimate? _lastTranslationEstimate;
    private string _translationEstimateText = "";
    private string _translationEstimateDetail = "";
    private string _translationEstimateSignature = "";
    private string? _estimateScope;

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
            _lastObservedAvgRequestMs = null;
        }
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
        TranslationProject? project;
        bool runActive;
        lock (_taskControlSync)
        {
            project = _taskControlProject;
            runActive = _taskControlRunActive;
        }
        if (project is null || !runActive) return;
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
        lock (_taskControlSync) _lastPauseSaveTask = task;
    }

    /// <summary>由 RunTranslationAsync / StartQueueAsync 的 finally 首行调用：复位暂停门与状态（不改变已保存结果）。</summary>
    private void EndTaskControl()
    {
        var service = _taskControlService;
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
        var gate = _taskGate;
        if (gate is not null)
        {
            gate.Drained -= OnTaskGateDrained;
            gate.Reset();
        }
        lock (_taskControlSync)
        {
            _taskGate = null;
            _taskControlService = null;
            _taskControlProject = null;
            _taskControlRunActive = false;
            _taskControlQueueMode = false;
        }
        _lastPauseSaved = false;
        _translationEstimateSignature = "";
        NotifyTaskControlStateChanged();
        OnPropertyChanged(nameof(TranslationEstimateText));
        OnPropertyChanged(nameof(TranslationEstimateDetailText));
        OnPropertyChanged(nameof(LastTranslationEstimate));
    }

    /// <summary>由 MainViewModel.Stop() 首行调用：立即取消（释放暂停门上等待者），再刷新状态文案。</summary>
    private void OnTaskControlStopRequested()
    {
        try { _cts?.Cancel(); } catch { }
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
        StatusText = "正在暂停：等待在途请求收尾…";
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

    /// <summary>一行预估文本（供确认弹窗/状态栏直接绑定；首次读取自动计算，只读）。</summary>
    public string TranslationEstimateText
    {
        get { EnsureTaskControlEstimate(); return _translationEstimateText; }
    }

    /// <summary>多行预估明细（含假设与不确定性）。</summary>
    public string TranslationEstimateDetailText
    {
        get { EnsureTaskControlEstimate(); return _translationEstimateDetail; }
    }

    /// <summary>一行预估文本的别名。</summary>
    public string TranslationEstimateSummary => TranslationEstimateText;

    /// <summary>最近一次预估的结构化结果（含 tokens/费用是否已知/耗时/预算状态/不确定性说明）。</summary>
    public TranslationEstimate? LastTranslationEstimate
    {
        get { EnsureTaskControlEstimate(); return _lastTranslationEstimate; }
    }

    /// <summary>
    /// 预估开跑前的请求数/tokens/费用/耗时。纯只读本地计算（不调用模型、不产生费用、不修改项目/设置/用量账本）。
    /// scope：null/"all"/"translate"/"pending" = 全部未翻译（按当前上下文范围）；"map"/"currentMap" = 当前选中地图；
    /// "wholePack"/"whole-pack"/"file"/"pack" = 整包翻译（强制 file 上下文范围）。
    /// </summary>
    public Task<TranslationEstimate> EstimateTranslationAsync(string? scope = null)
    {
        EnsureTaskControlInitialized();
        var estimate = ComputeTranslationEstimate(scope, out _);
        _estimateScope = scope;
        _lastTranslationEstimate = estimate;
        _translationEstimateText = estimate.SummaryText;
        _translationEstimateDetail = estimate.DetailText;
        _translationEstimateSignature = BuildEstimateSignature(scope);
        OnPropertyChanged(nameof(TranslationEstimateText));
        OnPropertyChanged(nameof(TranslationEstimateDetailText));
        OnPropertyChanged(nameof(TranslationEstimateSummary));
        OnPropertyChanged(nameof(LastTranslationEstimate));
        return Task.FromResult(estimate);
    }

    /// <summary>同步刷新当前 scope 的预估并返回结构化结果（只读）。</summary>
    public TranslationEstimate RefreshTranslationEstimate(string? scope = null)
    {
        var task = EstimateTranslationAsync(scope);
        return task.GetAwaiter().GetResult();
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
        var sig = BuildEstimateSignature(_estimateScope);
        if (_lastTranslationEstimate is not null && string.Equals(sig, _translationEstimateSignature, StringComparison.Ordinal)) return;
        var estimate = ComputeTranslationEstimate(_estimateScope, out _);
        _lastTranslationEstimate = estimate;
        _translationEstimateText = estimate.SummaryText;
        _translationEstimateDetail = estimate.DetailText;
        _translationEstimateSignature = sig;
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
        return TranslationEstimator.Estimate(Project, Settings, selector, contextScope, _lastObservedAvgRequestMs, label);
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
        return string.Join("|",
            (scope ?? "").Trim().ToLowerInvariant(), Project?.GameId ?? "", Project?.Revision ?? -1,
            pending.ToString(), chars.ToString(), hash.ToString(), mapId.ToString(), RetryFailed.ToString(),
            Settings.ProviderId ?? "", ps?.Model ?? "", ps?.BaseUrl ?? "",
            (ps?.PromptPricePerMillion ?? 0).ToString("R", CultureInfo.InvariantCulture),
            (ps?.CompletionPricePerMillion ?? 0).ToString("R", CultureInfo.InvariantCulture),
            ps?.MaxCharsPerRequest ?? 0, ps?.RequestsPerSecond ?? 0, Settings.BatchOverride, Settings.Concurrency, Settings.RetryCount,
            Settings.ContextScope ?? "", Settings.UseGlossary, Settings.CacheEnabled, Settings.ProtectControlCodes,
            Settings.UsageBudgetTokens, Settings.UsagePromptTokensTotal, Settings.UsageCompletionTokensTotal, Settings.UsageRequestsTotal,
            _lastObservedAvgRequestMs?.ToString("R", CultureInfo.InvariantCulture) ?? "");
    }
}
