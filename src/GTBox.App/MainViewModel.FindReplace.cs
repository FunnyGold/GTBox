using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Proofread;
using GTBox.Core.Storage;
using PreviewModel = GTBox.Core.Proofread.FindReplacePreview;

namespace GTBox.App;

/// <summary>
/// 校对安全网（P0）：查找替换（预览 → 确认应用 → 撤销）与单条译文编辑历史。
///
/// 设计要点（与 MainViewModel.cs 零改动、全部通过 partial 懒接入）：
/// · 预览不碰任何数据；应用只接受当前“待应用预览”且只改预览时译文仍未变的条目；
/// · 应用/撤销把修改写进内存后 await ProjectSaveQueue.Enqueue(...)，确认落盘才算成功；
///   保存失败（冲突/磁盘失败）回滚内存并返回错误，不推撤销批次；
/// · 撤销批次后进先出（最多 FindReplaceEngine.MaxUndoBatches 批）；单条编辑历史每条最多 50 次；
/// · 项目换了（Project 引用变化）时，任何本页 API 调用都会同步清空旧项目的预览/撤销/历史；
/// · 本文件不弹任何确认框：UI 层先展示预览摘要/明细并让用户确认，再调用 ApplyFindReplaceAsync。
/// </summary>
public partial class MainViewModel
{
    private const string DefaultFindReplaceSummary = "输入查找内容后先「预览」，确认无误再「应用」。";

    private readonly TranslationEditJournal _proofreadJournal = new(TranslationEditJournal.DefaultMaxPerSegment);
    private readonly List<FindReplaceUndoBatch> _findReplaceUndo = new();
    private PreviewModel? _pendingFindReplacePreview;
    private PreviewModel? _lastFindReplacePreview;
    private TranslationProject? _proofreadProjectRef;
    private bool _proofreadBusy;
    private Segment? _proofreadSelectedSegment;
    private string _findReplaceSummary = DefaultFindReplaceSummary;

    private string _findReplaceFind = "";
    private string _findReplaceWith = "";
    private bool _findReplaceMatchCase;
    private bool _findReplaceWholeWord;
    private bool _findReplaceUseRegex;
    private bool _findReplaceProtectControlCodes = true;
    private int _findReplaceRegexTimeoutMs = FindReplaceEngine.DefaultRegexTimeoutMs;
    private bool _findReplaceScopeAllProject = true;
    // F-25 新 Shell：翻译中心列表由 Shell 本地筛选（筛选 chip/搜索框）并从全量项目构建，不再同步 VM 旧 Segments。
    // Shell 每次刷新列表后把当前可见（已筛选/截断）条数写入这里，供范围说明与预览警告使用。
    private int? _findReplaceCurrentFilteredCount;

    /// <summary>数据被本模块改动并成功保存后触发（在调用线程/await 恢复线程上）。Shell 可订阅它刷新自己的行集合。</summary>
    public event Action? ProofreadDataChanged;

    // ───────────── 查找替换选项（供 UI 绑定） ─────────────

    public string FindReplaceFind
    {
        get => _findReplaceFind;
        set { _findReplaceFind = value ?? ""; OnPropertyChanged(); OnFindReplaceOptionChanged(); }
    }

    public string FindReplaceWith
    {
        get => _findReplaceWith;
        set { _findReplaceWith = value ?? ""; OnPropertyChanged(); OnFindReplaceOptionChanged(); }
    }

    public bool FindReplaceMatchCase
    {
        get => _findReplaceMatchCase;
        set { _findReplaceMatchCase = value; OnPropertyChanged(); OnFindReplaceOptionChanged(); }
    }

    public bool FindReplaceWholeWord
    {
        get => _findReplaceWholeWord;
        set { _findReplaceWholeWord = value; OnPropertyChanged(); OnFindReplaceOptionChanged(); }
    }

    public bool FindReplaceUseRegex
    {
        get => _findReplaceUseRegex;
        set { _findReplaceUseRegex = value; OnPropertyChanged(); OnFindReplaceOptionChanged(); }
    }

    public bool FindReplaceProtectControlCodes
    {
        get => _findReplaceProtectControlCodes;
        set { _findReplaceProtectControlCodes = value; OnPropertyChanged(); OnFindReplaceOptionChanged(); }
    }

    public int FindReplaceRegexTimeoutMs
    {
        get => _findReplaceRegexTimeoutMs;
        set { _findReplaceRegexTimeoutMs = value; OnPropertyChanged(); OnFindReplaceOptionChanged(); }
    }

    /// <summary>未翻译（空白译文）条目总是跳过，不参与查找替换；此属性恒为 true，便于界面展示保护说明。</summary>
    public bool FindReplaceSkipUntranslated => true;

    // ───────────── 查找替换范围（F-25） ─────────────

    /// <summary>
    /// 默认范围选择：true（默认）=整个项目（全量 project.Segments，不受当前筛选与界面 3000 条显示上限影响）；
    /// false=可选的“当前筛选后的 Segments”。命令入口与新 Shell 默认走 <see cref="FindReplacePreviewForDefaultScope"/>；
    /// 旧的 <see cref="FindReplacePreview"/> 无参/显式 scope 重载保持兼容语义，供既有调用方/测试使用。
    /// </summary>
    public bool FindReplaceScopeAllProject
    {
        get => _findReplaceScopeAllProject;
        set
        {
            if (_findReplaceScopeAllProject == value) return;
            _findReplaceScopeAllProject = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FindReplaceScopeText));
            OnFindReplaceOptionChanged();
        }
    }

    /// <summary>当前默认范围的醒目说明（供界面就近展示；全项目/当前筛选两选一）。</summary>
    public string FindReplaceScopeText
    {
        get
        {
            SyncProofreadProject();
            var project = Project;
            if (project is null) return "没有翻译项目";
            var visible = _findReplaceCurrentFilteredCount ?? Segments.Count;
            return _findReplaceScopeAllProject
            ? $"整个项目：{project.Segments.Count:N0} 条（不受筛选/列表显示上限影响）"
            : $"当前筛选范围：{visible:N0}/{project.Segments.Count:N0} 条（仅当前翻译列表筛选结果/显示上限内条目；恢复“整个项目范围”可处理全部）";
        }
    }

    /// <summary>F-25：新 Shell 本地筛选后的当前列表条数（0..3000）。仅影响范围说明/子集警告；预览和实际扫描仍由调用方传入当前列表或全项目决定。</summary>
    public void SetFindReplaceCurrentFilteredCount(int count)
    {
        count = Math.Max(0, count);
        if (_findReplaceCurrentFilteredCount == count) return;
        _findReplaceCurrentFilteredCount = count;
        OnPropertyChanged(nameof(FindReplaceScopeText));
    }

    /// <summary>最近一次预览的范围警告（独立于长摘要，供界面醒目显示；无警告为空串）。</summary>
    public string FindReplaceScopeWarning
    {
        get
        {
            SyncProofreadProject();
            return _lastFindReplacePreview is { HasError: false } p && p.Warnings.Count > 0 ? string.Join(" ", p.Warnings) : "";
        }
    }

    // ───────────── 只读状态（供 UI 绑定） ─────────────

    public bool IsProofreadBusy
    {
        get { SyncProofreadProject(); return _proofreadBusy; }
    }

    public string FindReplaceSummary
    {
        get { SyncProofreadProject(); return _findReplaceSummary; }
    }

    public PreviewModel? LastFindReplacePreview
    {
        get { SyncProofreadProject(); return _lastFindReplacePreview; }
    }

    public bool HasPendingFindReplacePreview
    {
        get { SyncProofreadProject(); return _pendingFindReplacePreview is { HasChanges: true }; }
    }

    public bool CanUndoFindReplace
    {
        get { SyncProofreadProject(); return Project is not null && !_proofreadBusy && _findReplaceUndo.Count > 0; }
    }

    public int FindReplaceUndoCount
    {
        get { SyncProofreadProject(); return _findReplaceUndo.Count; }
    }

    public string FindReplaceUndoSummary
    {
        get
        {
            SyncProofreadProject();
            return _findReplaceUndo.Count == 0
                ? "暂无可撤销的查找替换"
                : $"可撤销 {_findReplaceUndo.Count} 批查找替换（后进先出，最近一批：{ShortPreview(_findReplaceUndo[^1].Summary)}）";
        }
    }

    /// <summary>单条撤销的目标（由 Shell 在选中行变化时写入）；命令无参时也用它。</summary>
    public Segment? ProofreadSelectedSegment
    {
        get { SyncProofreadProject(); return _proofreadSelectedSegment; }
        set
        {
            SyncProofreadProject();
            if (ReferenceEquals(_proofreadSelectedSegment, value)) return;
            _proofreadSelectedSegment = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LastTranslationEditUndo));
            OnPropertyChanged(nameof(CanUndoLastTranslationEdit));
            _undoLastTranslationEditCommand?.RaiseCanExecuteChanged();
        }
    }

    /// <summary>选中条目下一步单条撤销的说明；没有历史/不可撤销时返回空串或原因。</summary>
    public string LastTranslationEditUndo
    {
        get
        {
            SyncProofreadProject();
            var seg = _proofreadSelectedSegment;
            if (seg is null) return "";
            var last = _proofreadJournal.PeekLast(seg);
            if (last is null) return "";
            if (!string.Equals(seg.Translated ?? "", last.NewValue, StringComparison.Ordinal))
                return "译文已被后续修改，旧历史无法撤销";
            return $"撤销后：{ShortPreview(last.NewValue)} → {ShortPreview(last.OldValue)}（{last.SourceLabel}）";
        }
    }

    public bool CanUndoLastTranslationEdit
    {
        get
        {
            SyncProofreadProject();
            return _proofreadSelectedSegment is { } seg && Project is not null && !_proofreadBusy && CanUndoLastEditFor(seg);
        }
    }

    // ───────────── 命令（参数约定见 docs/evidence/p0-proofread-backend.md） ─────────────

    private RelayCommand? _findReplacePreviewCommand;
    /// <summary>用当前选项和 <see cref="FindReplaceScopeAllProject"/> 选定的范围（默认整个项目）做预览；新 Shell 与命令入口统一走这里。</summary>
    public RelayCommand FindReplacePreviewCommand => _findReplacePreviewCommand ??= new RelayCommand(
        () => FindReplacePreviewForDefaultScope(),
        () => { SyncProofreadProject(); return Project is not null && !_proofreadBusy; });

    private AsyncRelayCommand? _findReplaceApplyCommand;
    /// <summary>应用最近一次待确认预览（预览后选项再改动会使它失效）。</summary>
    public AsyncRelayCommand FindReplaceApplyCommand => _findReplaceApplyCommand ??= new AsyncRelayCommand(
        async () => { await ApplyFindReplaceAsync(); },
        () => { SyncProofreadProject(); return Project is not null && !_proofreadBusy && _pendingFindReplacePreview is { HasChanges: true }; });

    private AsyncRelayCommand? _undoFindReplaceCommand;
    /// <summary>撤销最近一次成功的查找替换批次（后进先出）。</summary>
    public AsyncRelayCommand UndoFindReplaceCommand => _undoFindReplaceCommand ??= new AsyncRelayCommand(
        async () => { await UndoFindReplaceAsync(); },
        () => { SyncProofreadProject(); return Project is not null && !_proofreadBusy && _findReplaceUndo.Count > 0; });

    private RelayCommand? _undoLastTranslationEditCommand;
    /// <summary>
    /// 参数：Segment 对象，或唯一匹配的 Segment.Id 字符串；重复 Id 的裸字符串会被拒绝（绝不猜第一条），请传 Segment 对象。
    /// 省略参数时用 ProofreadSelectedSegment；显式参数解析失败时不会回退到选中项。也可直接 await UndoLastTranslationEditAsync(seg)。
    /// </summary>
    public RelayCommand UndoLastTranslationEditCommand => _undoLastTranslationEditCommand ??= new RelayCommand(
        ExecuteUndoLastTranslationEditFromCommand,
        p =>
        {
            SyncProofreadProject();
            var seg = p is null ? _proofreadSelectedSegment : ResolveProofreadSegment(p);
            return Project is not null && !_proofreadBusy && seg is not null && CanUndoLastEditFor(seg);
        });

    // ───────────── 预览（只读，不改任何数据） ─────────────

    /// <summary>
    /// 兼容入口：用 VM 当前选项生成预览并记为“待应用预览”。不修改任何 Segment、不写盘。
    /// scope 为 null 时沿用旧语义：VM 当前筛选后的 <see cref="Segments"/>（受 FilterIndex/LangFilterIndex/SearchText 与 3000 条上限影响）；
    /// 非 null 时只处理显式传入的行集合。新调用方/默认全项目请用 <see cref="FindReplacePreviewForDefaultScope"/>。
    /// </summary>
    public PreviewModel FindReplacePreview(IEnumerable<Segment>? scope = null)
        => PreviewFindReplace(scope, scope is null ? FindReplaceScopeKind.CurrentFiltered : FindReplaceScopeKind.Explicit);

    /// <summary>
    /// F-25 推荐的默认预览入口：<see cref="FindReplaceScopeAllProject"/> 为 true（默认）时扫描整个项目（全量 project.Segments，
    /// 不受当前筛选或界面 3000 条显示上限影响）；为 false 时扫描当前筛选后的 <see cref="Segments"/>。
    /// 预览与后续 <see cref="ApplyFindReplaceAsync"/> 使用同一份待应用预览及范围，摘要/警告明确标注实际范围。
    /// </summary>
    public PreviewModel FindReplacePreviewForDefaultScope(IEnumerable<Segment>? currentFilteredScope = null)
    {
        SyncProofreadProject();
        var project = Project;
        if (project is null) return PreviewFindReplace(Array.Empty<Segment>(), FindReplaceScopeKind.Explicit);
        return _findReplaceScopeAllProject
        ? PreviewFindReplace(project.Segments, FindReplaceScopeKind.AllProject)
        : PreviewFindReplace((currentFilteredScope ?? Segments).ToList(), FindReplaceScopeKind.CurrentFiltered);
    }

    private enum FindReplaceScopeKind { Explicit, CurrentFiltered, AllProject }

    private PreviewModel PreviewFindReplace(IEnumerable<Segment>? scope, FindReplaceScopeKind kind)
    {
        SyncProofreadProject();
        var project = Project;
        if (project is null)
        {
            var none = new PreviewModel { Error = "没有翻译项目。", Summary = "没有翻译项目。" };
            return RememberPreview(none, "没有翻译项目。");
        }

    var actualScope = (scope ?? (kind == FindReplaceScopeKind.AllProject ? project.Segments : Segments)).ToList();
    var preview = FindReplaceEngine.Preview(project, actualScope, BuildFindReplaceOptions());

        if (!preview.HasError)
        {
            var total = project.Segments.Count;
            if (kind == FindReplaceScopeKind.CurrentFiltered)
            {
        var visible = actualScope.Count;
        if (visible < total && visible >= 3000)
            preview.Warnings.Add($"当前范围是界面筛选后的前 {visible:N0} 条（项目共 {total:N0} 条，列表已截断）；如需处理全部条目请先清除筛选，或恢复默认的整个项目范围。");
        else if (visible < total)
            preview.Warnings.Add($"当前范围仅是界面筛选后的 {visible:N0} 条（项目共 {total:N0} 条）；如需处理全部译文请先清除筛选或恢复默认的整个项目范围。");
            }
            else if (kind == FindReplaceScopeKind.Explicit && preview.ScannedSegments < total)
            {
                preview.Warnings.Add($"当前范围仅是调用方显式传入的 {preview.ScannedSegments:N0} 条（项目共 {total:N0} 条），不是整个项目；如需处理全部译文请使用默认的整个项目范围。");
            }
        }

        var summary = preview.Warnings.Count == 0
            ? preview.Summary
            : preview.Summary + " 注意：" + string.Join(" ", preview.Warnings);
        return RememberPreview(preview, summary);
    }

    /// <summary>按谓词在完整项目译文里圈定范围并预览（谓词为 null 时取整个项目）。</summary>
    public PreviewModel FindReplacePreviewWhere(Func<Segment, bool>? predicate)
    {
        SyncProofreadProject();
        var project = Project;
        if (project is null) return FindReplacePreview(Array.Empty<Segment>());
        var scope = predicate is null ? project.Segments : project.Segments.Where(predicate);
        return FindReplacePreview(scope);
    }

    private PreviewModel RememberPreview(PreviewModel preview, string summary)
    {
        _pendingFindReplacePreview = preview.HasChanges ? preview : null;
        _lastFindReplacePreview = preview;
    _findReplaceSummary = summary;
    OnPropertyChanged(nameof(FindReplaceScopeWarning));
    OnPropertyChanged(nameof(FindReplaceScopeText));
        if (preview.HasError) StatusText = preview.Error;
        else if (preview.HasChanges) StatusText = "查找替换预览：" + preview.Summary + " 请确认后再应用。";
        else StatusText = preview.Summary;
        PublishProofreadState();
        return preview;
    }

    // ───────────── 应用（写内存 → 入队保存并等待落盘；失败回滚） ─────────────

    /// <summary>
    /// 确认并应用当前待应用预览。preview 省略时使用最近一次预览；若显式传入则必须与待应用预览是同一对象（已应用/被新预览取代的旧预览会被拒绝）。
    /// 成功后：译文已更新、已 await ProjectSaveQueue 落盘、批次进入撤销栈、每条修改也记入单条编辑历史。
    /// 保存失败时回滚内存修改且不产生撤销批次。
    /// </summary>
    public async Task<FindReplaceApplyResult> ApplyFindReplaceAsync(PreviewModel? preview = null)
    {
        SyncProofreadProject();
        var project = Project;
        if (project is null) return ApplyFailure("没有翻译项目。");
        if (_proofreadBusy) return ApplyFailure("上一项校对操作仍在保存，请稍候。");

        var pending = _pendingFindReplacePreview;
        if (pending is null) return ApplyFailure("请先预览查找替换，确认后再应用。");
        if (!ReferenceEquals(pending, _lastFindReplacePreview)) return ApplyFailure("请先预览查找替换，确认后再应用。");
        if (preview is not null && !ReferenceEquals(preview, pending))
            return ApplyFailure("这次预览已不是最新待确认预览（可能已应用或被新的预览取代），请重新预览后再确认。");

        _proofreadBusy = true;
        PublishProofreadState();

        FindReplaceApplyResult result;
        try
        {
            result = FindReplaceEngine.Apply(project, pending);
        }
        catch (Exception ex)
        {
            _proofreadBusy = false;
            PublishProofreadState();
            return ApplyFailure("应用查找替换时出错：" + ex.Message);
        }

        if (!result.Success)
        {
            _proofreadBusy = false;
            _pendingFindReplacePreview = null;
            var msg = (result.Error.Length > 0 ? result.Error : "预览已失效。") + " 请重新预览。";
            _findReplaceSummary = msg;
            StatusText = msg;
            if (result.RejectedTemplates > 0) Ui.Error(msg);
            PublishProofreadState();
            return result with { Error = msg, Summary = msg };
        }

        var saved = await SaveProofreadChangesAsync("find-replace");
        if (!saved)
        {
            // 保存失败：只把仍是本批次写入的值回滚（不覆盖并发产生的新编辑）。
            if (result.Batch is not null) FindReplaceEngine.RollbackApplied(project, result.Batch);
            _proofreadBusy = false;
            var msg = "保存失败（项目可能被外部修改、磁盘不可写或写入冲突），本次查找替换已回滚内存，未生效。";
            _findReplaceSummary = msg;
            StatusText = msg;
            PublishProofreadState();
            return result with
            {
                Success = false, Error = msg, Summary = msg,
                AppliedSegments = 0, AppliedMatches = 0
            };
        }

        if (result.Batch is not null)
        {
            _findReplaceUndo.Add(result.Batch);
            while (_findReplaceUndo.Count > FindReplaceEngine.MaxUndoBatches) _findReplaceUndo.RemoveAt(0);
            foreach (var item in result.Batch.Items)
                _proofreadJournal.Record(item.Segment, item.Before, item.After, "find-replace");
        }
    _pendingFindReplacePreview = null;
    // 查找替换已应用：旧预览明细不再代表当前数据，清掉避免 UI 继续显示陈旧的“苹果汁 → 梨汁”。
    _lastFindReplacePreview = null;
    _proofreadBusy = false;

        var tail = $"（已保存到项目文件；现在有 {_findReplaceUndo.Count} 批替换可撤销）";
        _findReplaceSummary = result.Summary + tail;
        StatusText = _findReplaceSummary;

        ApplyFilter();                 // 让旧列表按当前筛选刷新；Shell 新列表可订阅 ProofreadDataChanged
        MarkTranslationsEdited();
        PublishProofreadState();
        ProofreadDataChanged?.Invoke();
        return result;
    }

    private static FindReplaceApplyResult ApplyFailure(string message) => new()
    {
        Success = false, Error = message, Summary = message, AppliedSegments = 0, AppliedMatches = 0
    };

    // ───────────── 撤销查找替换 ─────────────

    /// <summary>
    /// 撤销最近一次成功的查找替换批次并 await 保存；只恢复“当前值仍等于替换后值”的条目，
    /// 已被后续编辑改过的条目跳过并报告 SkippedStale。全部过期时返回失败、批次保留、不改数据。
    /// 成功后把这次恢复也记入单条编辑历史（来源 undo-find-replace）。
    /// </summary>
    public async Task<FindReplaceUndoResult> UndoFindReplaceAsync()
    {
        SyncProofreadProject();
        var project = Project;
        if (project is null) return UndoFailure("没有翻译项目。");
        if (_proofreadBusy) return UndoFailure("上一项校对操作仍在保存，请稍候。");
        if (_findReplaceUndo.Count == 0) return UndoFailure("没有可撤销的查找替换批次。");

        var batch = _findReplaceUndo[^1];
        _proofreadBusy = true;
        PublishProofreadState();

        FindReplaceUndoResult result;
        try
        {
            result = FindReplaceEngine.Undo(project, batch);
        }
        catch (Exception ex)
        {
            _proofreadBusy = false;
            PublishProofreadState();
            return UndoFailure("撤销查找替换时出错：" + ex.Message);
        }

        if (!result.Success)
        {
            _proofreadBusy = false;
            var msg = (result.Error.Length > 0 ? result.Error : "无法撤销。") + " 该批撤销仍保留，可先撤销后续编辑后再试。";
            _findReplaceSummary = msg;
            StatusText = msg;
            PublishProofreadState();
            return result with { Error = msg, Summary = msg };
        }

        var saved = await SaveProofreadChangesAsync("undo-find-replace");
        if (!saved)
        {
            // 回滚：把刚恢复到 Before 的值改回 After（只改仍等于 Before 的条目）。
            foreach (var item in result.RestoredItems)
                if (string.Equals(item.Segment.Translated ?? "", item.Before, StringComparison.Ordinal))
                    item.Segment.Translated = item.After;
            _proofreadBusy = false;
            var msg = "撤销保存失败（项目可能被外部修改或磁盘不可写），内存已回滚到撤销前的状态；该批撤销仍保留。";
            _findReplaceSummary = msg;
            StatusText = msg;
            PublishProofreadState();
            return result with { Success = false, Error = msg, Summary = msg, RestoredSegments = 0 };
        }

    _findReplaceUndo.RemoveAt(_findReplaceUndo.Count - 1);
    foreach (var item in result.RestoredItems)
        _proofreadJournal.Record(item.Segment, item.After, item.Before, "undo-find-replace");
    // 已撤销：旧预览明细同样过期，清掉；摘要/撤销态由下方通知刷新。
    _pendingFindReplacePreview = null;
    _lastFindReplacePreview = null;
    _proofreadBusy = false;
        _findReplaceSummary = result.Summary + "（已保存到项目文件）";
        StatusText = _findReplaceSummary;

        ApplyFilter();
        MarkTranslationsEdited();
        PublishProofreadState();
        ProofreadDataChanged?.Invoke();
        return result;
    }

    private static FindReplaceUndoResult UndoFailure(string message) => new()
    {
        Success = false, Error = message, Summary = message, RestoredSegments = 0
    };

    // ───────────── 单条译文编辑历史 ─────────────

    /// <summary>
    /// 封装后的单条译文修改入口：把 segment.Translated 从当前值改成 newValue，并记录一条编辑历史（旧值/新值）。
    /// 不写盘、不弹窗：沿用 Shell 现有 650ms 防抖保存机制（Shell 只需在保存前调用本方法，而不是继续直接依赖 TwoWay 绑定）。
    /// 若当前译文已等于 newValue 返回 false。返回值表示是否发生了修改（历史由 journal 自动处理链断裂）。
    /// </summary>
    public bool CommitTranslationEdit(Segment? segment, string? newValue, string source = "commit")
    {
        SyncProofreadProject();
        var project = Project;
        if (project is null || segment is null) return false;
        if (!IsInProject(project, segment)) return false;

        var oldValue = segment.Translated ?? "";
        var next = newValue ?? "";
        if (string.Equals(oldValue, next, StringComparison.Ordinal)) return false;
        if (!GTBox.Core.Translation.TemplatePlaceholderGuard.IsAcceptableSegment(segment.Kind, segment.Original, next))
        {
            segment.Failed = true;
            segment.Error = GTBox.Core.Translation.TemplatePlaceholderGuard.InvalidMessage;
            Ui.Error("修改未保存：" + GTBox.Core.Translation.TemplatePlaceholderGuard.InvalidMessage);
            return false;
        }

        segment.Translated = next;
        _proofreadJournal.Record(segment, oldValue, next, string.IsNullOrWhiteSpace(source) ? "commit" : source);
        MarkTranslationsEdited();
        PublishEditHistoryState();
        ProofreadDataChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// 事后记录一次已经写入 segment.Translated 的编辑（供现有 TwoWay 绑定 + 失焦保存路径使用）：
    /// 调用前 segment.Translated 必须已等于 newValue；记录后可用 UndoLastTranslationEditAsync 撤销。
    /// 例如 GotFocus 时记住旧值 oldSnapshot，LostFocus 时调用 RecordTranslationEdit(seg, oldSnapshot, seg.Translated)。
    /// </summary>
    public bool RecordTranslationEdit(Segment? segment, string? oldValue, string? newValue, string source = "inline")
    {
        SyncProofreadProject();
        var project = Project;
        if (project is null || segment is null) return false;
        if (!IsInProject(project, segment)) return false;

        var oldV = oldValue ?? "";
        var newV = newValue ?? "";
        if (string.Equals(oldV, newV, StringComparison.Ordinal)) return false;
        if (!GTBox.Core.Translation.TemplatePlaceholderGuard.IsAcceptableSegment(segment.Kind, segment.Original, newV))
        {
            // TwoWay 绑定可能已先写入非法值：恢复旧译文并标 Failed；绝不记录历史或保存。
            segment.Translated = oldV;
            segment.Failed = true;
            segment.Error = GTBox.Core.Translation.TemplatePlaceholderGuard.InvalidMessage;
            Ui.Error("修改未保存：" + GTBox.Core.Translation.TemplatePlaceholderGuard.InvalidMessage);
            return false;
        }
        // 当前译文必须真的等于这次记录的新值，否则说明记录已过期/不是最新状态，不能写进历史链。
        if (!string.Equals(segment.Translated ?? "", newV, StringComparison.Ordinal)) return false;

        var ok = _proofreadJournal.Record(segment, oldV, newV, string.IsNullOrWhiteSpace(source) ? "inline" : source);
        if (ok)
        {
            PublishEditHistoryState();
            ProofreadDataChanged?.Invoke();
        }
        return ok;
    }

    /// <summary>便捷：用旧值快照 + 当前 segment.Translated 作为新值记录（LostFocus 后调用）。</summary>
    public bool NotifyTranslationEdited(Segment? segment, string? oldValue, string source = "inline")
        => RecordTranslationEdit(segment, oldValue, segment?.Translated ?? "", source);

    /// <summary>
    /// 把当前项目通过 ProjectSaveQueue 入队并等待落盘（可用于 CommitTranslationEdit / NotifyTranslationEdited 之后的立即保存；
    /// 返回 false 表示保存失败或冲突）。
    /// </summary>
    public async Task<bool> SaveProofreadChangesAsync(string reason = "translation-edit")
    {
        var project = Project;
        if (project is null) return false;
        try
        {
            return await ProjectSaveQueue.Enqueue(project,
                string.IsNullOrWhiteSpace(reason) ? "translation-edit" : reason);
        }
        catch (Exception ex)
        {
            Log.Warn("保存校对修改失败：" + ex.Message);
            return false;
        }
    }

    /// <summary>
    /// 撤销指定条目（省略时用 ProofreadSelectedSegment）最近一次编辑并 await 保存。
    /// 只有当译文当前值仍等于历史里的新值时才恢复旧值；否则拒绝并清空该条过期历史，绝不覆盖后续编辑。
    /// 保存失败时回滚内存并保留历史条目。成功后该条历史出栈（因此连续调用会逆序回退）。
    /// </summary>
    public async Task<TranslationEditUndoResult> UndoLastTranslationEditAsync(Segment? segment = null)
    {
        SyncProofreadProject();
        segment ??= _proofreadSelectedSegment;
        var project = Project;
        if (project is null) return TranslationEditUndoResult.Fail("没有翻译项目。");
        if (segment is null) return TranslationEditUndoResult.Fail("请先选中要撤销的单条译文。");
        if (!IsInProject(project, segment)) return TranslationEditUndoResult.Fail("该条目不属于当前项目。");
        if (_proofreadBusy) return TranslationEditUndoResult.Fail("上一项校对操作仍在保存，请稍候。");

        var last = _proofreadJournal.PeekLast(segment);
        if (last is null) return TranslationEditUndoResult.Fail("这条译文没有可撤销的编辑历史。");

        var current = segment.Translated ?? "";
        if (!string.Equals(current, last.NewValue, StringComparison.Ordinal))
        {
            _proofreadJournal.ClearSegment(segment);
            var msg = "这条译文在最近一次编辑之后又被修改，无法安全撤销；该条旧历史已清空。";
            StatusText = msg;
            PublishEditHistoryState();
            return TranslationEditUndoResult.Fail(msg);
        }

        _proofreadBusy = true;
        PublishProofreadState();

        segment.Translated = last.OldValue;
        var saved = await SaveProofreadChangesAsync("undo-translation-edit");
        if (!saved)
        {
            if (string.Equals(segment.Translated ?? "", last.OldValue, StringComparison.Ordinal))
                segment.Translated = last.NewValue;
            _proofreadBusy = false;
            var msg = "撤销保存失败（项目可能被外部修改或磁盘不可写），内存已回滚到撤销前的状态，历史条目仍保留。";
            StatusText = msg;
            PublishProofreadState();
            return TranslationEditUndoResult.Fail(msg);
        }

        _proofreadJournal.PopLast(segment);
        _proofreadBusy = false;

        var result = new TranslationEditUndoResult
        {
            Success = true,
            RestoredValue = last.OldValue,
            PreviousValue = last.NewValue,
            Source = last.Source,
            Summary = $"已撤销最近一次单条译文编辑（{last.SourceLabel}），恢复为编辑前的译文并已保存。"
        };
        StatusText = result.Summary;
        MarkTranslationsEdited();
        ApplyFilter();
        PublishProofreadState();
        ProofreadDataChanged?.Invoke();
        return result;
    }

    /// <summary>某条译文当前保留的编辑历史条数（最多 50）。</summary>
    public int GetTranslationEditHistoryCount(Segment? segment = null)
    {
        SyncProofreadProject();
        return _proofreadJournal.Count(segment ?? _proofreadSelectedSegment);
    }

    /// <summary>某条译文的编辑历史快照（旧→新）。</summary>
    public IReadOnlyList<TranslationEditEntry> GetTranslationEditHistory(Segment? segment = null)
    {
        SyncProofreadProject();
        return _proofreadJournal.Snapshot(segment ?? _proofreadSelectedSegment);
    }

    /// <summary>清空本模块的全部内存状态（预览/撤销批次/单条历史/选中）；Shell 在切换项目时可调用（不调用也会由懒同步自动清空）。</summary>
    public void ResetProofreadState()
    {
        _proofreadProjectRef = null;
        SyncProofreadProject();
    }

    // ───────────── 内部辅助 ─────────────

    private FindReplaceOptions BuildFindReplaceOptions() => new()
    {
        Find = _findReplaceFind ?? "",
        ReplaceWith = _findReplaceWith ?? "",
        MatchCase = _findReplaceMatchCase,
        WholeWord = _findReplaceWholeWord,
        UseRegex = _findReplaceUseRegex,
        ProtectControlCodes = _findReplaceProtectControlCodes,
        RegexTimeoutMs = _findReplaceRegexTimeoutMs
    };

    private void OnFindReplaceOptionChanged()
    {
        // 预览后任何选项变化都让“待应用预览”失效，避免用户看到的预览与实际应用不一致。
        if (_pendingFindReplacePreview is not null)
        {
            _pendingFindReplacePreview = null;
            _findReplaceSummary = "查找/替换选项已变化，请重新预览后再应用。";
            OnPropertyChanged(nameof(FindReplaceSummary));
            OnPropertyChanged(nameof(HasPendingFindReplacePreview));
            RaiseProofreadCommandStates();
        }
    }

    private void SyncProofreadProject()
    {
        var project = Project;
        if (ReferenceEquals(_proofreadProjectRef, project)) return;
        _proofreadProjectRef = project;
        _pendingFindReplacePreview = null;
        _lastFindReplacePreview = null;
        _findReplaceUndo.Clear();
        _proofreadJournal.ClearAll();
        _proofreadSelectedSegment = null;
        _findReplaceSummary = DefaultFindReplaceSummary;
        PublishProofreadState();
    }

    private void PublishProofreadState()
    {
        OnPropertyChanged(nameof(IsProofreadBusy));
        OnPropertyChanged(nameof(ProofreadSelectedSegment));
        PublishFindReplaceState();
        OnPropertyChanged(nameof(CanUndoLastTranslationEdit));
        OnPropertyChanged(nameof(LastTranslationEditUndo));
        RaiseProofreadCommandStates();
    }

    private void PublishFindReplaceState()
    {
        OnPropertyChanged(nameof(FindReplaceSummary));
        OnPropertyChanged(nameof(LastFindReplacePreview));
        OnPropertyChanged(nameof(HasPendingFindReplacePreview));
        OnPropertyChanged(nameof(CanUndoFindReplace));
        OnPropertyChanged(nameof(FindReplaceUndoCount));
        OnPropertyChanged(nameof(FindReplaceUndoSummary));
        OnPropertyChanged(nameof(FindReplaceScopeText));
        OnPropertyChanged(nameof(FindReplaceScopeWarning));
        RaiseProofreadCommandStates();
    }

    private void PublishEditHistoryState()
    {
        OnPropertyChanged(nameof(CanUndoLastTranslationEdit));
        OnPropertyChanged(nameof(LastTranslationEditUndo));
        OnPropertyChanged(nameof(FindReplaceUndoCount)); // 仅触发刷新，不改变批次
        _undoLastTranslationEditCommand?.RaiseCanExecuteChanged();
    }

    private void RaiseProofreadCommandStates()
    {
        _findReplacePreviewCommand?.RaiseCanExecuteChanged();
        _findReplaceApplyCommand?.RaiseCanExecuteChanged();
        _undoFindReplaceCommand?.RaiseCanExecuteChanged();
        _undoLastTranslationEditCommand?.RaiseCanExecuteChanged();
    }

    private static bool IsInProject(TranslationProject project, Segment segment)
    {
        for (var i = 0; i < project.Segments.Count; i++)
            if (ReferenceEquals(project.Segments[i], segment)) return true;
        return false;
    }

    private bool CanUndoLastEditFor(Segment segment)
    {
        var last = _proofreadJournal.PeekLast(segment);
        return last is not null && string.Equals(segment.Translated ?? "", last.NewValue, StringComparison.Ordinal);
    }

    private Segment? ResolveProofreadSegment(object? parameter)
    {
        var project = Project;
        if (project is null) return null;
        if (parameter is Segment seg)
            return IsInProject(project, seg) ? seg : null; // 只接受当前项目内的对象引用（不按 Id 猜）
        if (parameter is string id && !string.IsNullOrEmpty(id))
        {
            // 旧字符串参数兼容：若当前选中对象正好属于本项目且 Id 匹配，优先它（重复 Id 时不会误取首条）。
            var selected = _proofreadSelectedSegment;
            if (selected is not null && string.Equals(selected.Id, id, StringComparison.Ordinal) && IsInProject(project, selected))
                return selected;
            // 否则仅当项目内 Id 唯一匹配时才接受；重复 Id 无法确定目标 → 返回 null，由命令安全拒绝。
            Segment? unique = null;
            for (var i = 0; i < project.Segments.Count; i++)
            {
                var s = project.Segments[i];
                if (!string.Equals(s.Id, id, StringComparison.Ordinal)) continue;
                if (unique is not null) return null;
                unique = s;
            }
            return unique;
        }
        return null;
    }

    private void ExecuteUndoLastTranslationEditFromCommand(object? parameter)
    {
        SyncProofreadProject();
        var seg = parameter is null ? _proofreadSelectedSegment : ResolveProofreadSegment(parameter);
        if (seg is null)
        {
            StatusText = parameter is null
                ? "请先选中要撤销的单条译文。"
                : "无法确定要撤销的单条译文（参数不属于当前项目，或 Id 重复无法唯一定位）；请传入选中的 Segment 对象。";
            return;
        }
        _ = UndoLastTranslationEditFromCommandAsync(seg);
    }

    private async Task UndoLastTranslationEditFromCommandAsync(Segment seg)
    {
        try
        {
            await UndoLastTranslationEditAsync(seg);
        }
        catch (Exception ex)
        {
            Log.Warn("单条撤销命令失败：" + ex.Message);
            StatusText = "单条撤销失败：" + ex.Message;
        }
    }

    private static string ShortPreview(string? s)
    {
        s = (s ?? "").Replace("\r", "").Replace("\n", "⏎");
        return s.Length <= 24 ? s : s[..24] + "…";
    }
}
