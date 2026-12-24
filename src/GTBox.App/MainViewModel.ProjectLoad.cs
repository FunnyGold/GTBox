using System.Windows.Threading;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

public partial class MainViewModel
{
    private readonly bool _loadProjectsInBackground;
    private readonly Dispatcher? _uiDispatcher;
    private int _projectLoadVersion;
    private CancellationTokenSource? _projectLoadCts;
    private Task _projectLoadTask = Task.CompletedTask;
    private bool _isProjectLoading;
    private IDisposable? _projectLoadBusyLease;

    /// <summary>异步模式下正在后台读取项目；此期间 Project 为 null，旧项目已立即从 UI 状态移除。</summary>
    public bool IsProjectLoading => _isProjectLoading;

    private void SetProjectLoading(bool value)
    {
        if (_isProjectLoading == value) return;
        _isProjectLoading = value;
        OnPropertyChanged(nameof(IsProjectLoading));
        OnPropertyChanged(nameof(ProjectProgressPercent));
        OnPropertyChanged(nameof(ProjectProgressText));
    }

    /// <summary>等待当前选择版本的项目加载完成（若期间再次切换，等到最新版本完成）。UI 线程请 await，不要 .Wait()。</summary>
    public async Task WaitForProjectLoadAsync()
    {
        while (true)
        {
            var version = _projectLoadVersion;
            var task = _projectLoadTask;
            try { await task.ConfigureAwait(false); } catch { }
            if (version == _projectLoadVersion && !_isProjectLoading) return;
        }
    }

    /// <summary>
    /// 两阶段异步加载的第一阶段（必须在 UI 线程）：立即更新选择/清空旧项目显示态/禁用依赖项目的命令，
    /// 然后仅把纯数据文件读取与反序列化放到后台；第二阶段回 UI 线程一次性提交。
    /// </summary>
    private void BeginBackgroundSelect(GameEntry? value)
    {
        var version = ++_projectLoadVersion;
        try { _projectLoadCts?.Cancel(); _projectLoadCts?.Dispose(); } catch { }
        var cts = new CancellationTokenSource();
        _projectLoadCts = cts;
        // 本次后台加载持有自己的 Busy 租约；新选择先拿到新租约再释放旧租约，
        // 被取代的旧加载即使稍后才走到 finally，也只会重复 Dispose 自己的旧令牌。
        var loadBusy = value is not null ? AcquireBusy("项目加载") : null;
        var previousLoadBusy = _projectLoadBusyLease;
        _projectLoadBusyLease = loadBusy;
        previousLoadBusy?.Dispose();

        _selectedGame = value;
        var fileReady = PrepareProjectFileForLoad(value);
        _project = null;
        _justApplied = false;
        Segments.Clear();
        Backups.Clear();
        SaveBackups.Clear();
        OnPropertyChanged(nameof(Project));
        OnPropertyChanged(nameof(HasPatchBackup));
        OnPropertyChanged(nameof(SelectedGame));
        OnPropertyChanged(nameof(HasGame));
        OnPropertyChanged(nameof(GameTitle));
        OnPropertyChanged(nameof(GameEngineText));
        OnPropertyChanged(nameof(GamePath));
        OnPropertyChanged(nameof(CoverImagePath));
        Settings.LastGameId = value?.Id ?? "";
        SaveSettingsDebounced();
        SetProjectLoading(value is not null);
        RefreshStats();
        RefreshCommands();
        RefreshCheatStatus();
        ApplyGlossaryFilter();
        OnPropertyChanged(nameof(CoverStatus));
        OnPropertyChanged(nameof(CoverSourceText));
        OnPropertyChanged(nameof(RunHostLabel));

        if (value is null)
        {
            SetProjectLoading(false);
            _projectLoadTask = Task.CompletedTask;
            RefreshCommands();
            return;
        }
        var srcSnap = Settings.SourceLang;
        var tgtSnap = Settings.TargetLang;
        var gameId = value.Id;
        if (!fileReady)
        {
            // Round106：未找到/损坏/多份取消/旧工程未迁移时不会进入 LoadProjectCoreAsync，必须在这里释放“项目加载”Busy 租约，否则 Busy 永久为真、后续手动选择翻译文件或其他操作被卡住。
            try
            {
                if (ReferenceEquals(_projectLoadBusyLease, loadBusy)) _projectLoadBusyLease = null;
                loadBusy?.Dispose();
            }
            catch { }
            SetProjectLoading(false);
            _projectLoadTask = Task.CompletedTask;
            RefreshCommands();
            return;
        }
        _projectLoadTask = LoadProjectCoreAsync(gameId, version, cts, srcSnap, tgtSnap, loadBusy);
    }

    private async Task LoadProjectCoreAsync(string gameId, int version, CancellationTokenSource cts, string srcSnap, string tgtSnap, IDisposable? loadBusy)
    {
        TranslationProject? loaded = null;
        try
        {
            // 若该游戏还有后台排队/正在写的保存（A→B→A），先等它落盘再读，避免读到旧版本。
            await ProjectSaveQueue.FlushAsync(gameId).ConfigureAwait(false);
            // 后台只做纯文件读取 + JSON 反序列化到全新对象图；不触碰任何 WPF 绑定/集合/Dispatcher。
            loaded = await Task.Run(() => ProjectStore.Load(gameId), cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) { GTBox.Core.Log.Warn("后台读取翻译项目失败：" + ex.Message); }
        if (cts.IsCancellationRequested || version != _projectLoadVersion) return;
        var dispatcher = _uiDispatcher;
        if (dispatcher is null) return;
        try
        {
            await dispatcher.InvokeAsync(() =>
            {
                if (version != _projectLoadVersion || cts.IsCancellationRequested || !string.Equals(SelectedGame?.Id, gameId, StringComparison.Ordinal))
                    return;
                CommitLoadedProject(loaded, srcSnap, tgtSnap, cts);
            }, DispatcherPriority.Background);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { GTBox.Core.Log.Warn("提交后台加载项目失败：" + ex.Message); }
        finally
        {
            // 提交阶段若异常（或取消发生在同一版本上），保证 loading 不会永久卡住等待者，
            // 并在 UI 收尾后释放本次加载自己的忙碌租约（被新选择取代时旧租约已提前释放，Dispose 幂等）。
            var uiDisp = _uiDispatcher;
            if (uiDisp is null)
            {
                loadBusy?.Dispose();
            }
            else
            {
                try
                {
                    uiDisp.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            if (version == _projectLoadVersion && _isProjectLoading)
                            {
                                SetProjectLoading(false);
                                RefreshCommands();
                            }
                        }
                        finally
                        {
                            loadBusy?.Dispose();
                        }
                    }));
                }
                catch { loadBusy?.Dispose(); }
            }
        }
    }

    /// <summary>
    /// 翻译周期/结束的保存回调：返回项目快照是否真正落盘（ProjectSaveQueue.Enqueue 的结果）。
    /// 由 TranslationService 在线程池调用，因此这里等待 Enqueue 完成不会阻塞 UI 线程；
    /// 若队列写盘失败、被外部版本冲突拒绝或入队异常，一律返回 false，由翻译服务置 saveFailed 并在返回前抛 ProjectSaveFailedException。
    /// </summary>
    private bool RequestTranslationSave(TranslationProject project, TranslationCache cache, string reason)
    {
        var saved = false;
        try
        {
            saved = ProjectSaveQueue.Enqueue(project, "translation:" + reason).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            GTBox.Core.Log.Warn($"翻译检查点保存（{reason}）入队失败：{ex.Message}");
            saved = false;
        }
        // 缓存只是加速数据：项目保存失败时也尽力写缓存，但绝不让缓存结果掩盖项目保存失败。
        try { cache.Save(reason == "final"); }
        catch (Exception ex) { GTBox.Core.Log.Warn("保存翻译缓存失败：" + ex.Message); }
        if (!saved) GTBox.Core.Log.Warn($"翻译检查点保存（{reason}）失败或被外部版本冲突拒绝：{project.GameId}");
        return saved;
    }

    private void CommitLoadedProject(TranslationProject? loaded, string srcSnap, string tgtSnap, CancellationTokenSource cts)
    {
        if (loaded is not null && loaded.Segments.Count == 0) loaded = null;
        _project = loaded;
        if (_project is not null)
        {
            // 加载期间用户若主动改了语言设置，不拿旧项目的值覆盖用户新选择。
            if (Settings.SourceLang == srcSnap) Settings.SourceLang = _project.SourceLang;
            if (Settings.TargetLang == tgtSnap) Settings.TargetLang = _project.TargetLang;
            OnPropertyChanged(nameof(SelectedSourceLang));
            OnPropertyChanged(nameof(SelectedTargetLang));
        }
        OnPropertyChanged(nameof(Project));
        ApplyFilter();
        RefreshBackupList();

        QueueHistory.Clear();
        foreach (var h in QueueHistoryStore.Load().Take(50)) QueueHistory.Add(h);
        RebuildHistoryFilter();
        TranslationQueue.Clear();
        foreach (var e in QueueStore.Load())
            TranslationQueue.Add(new QueueItem
            {
                GameId = e.GameId, GameName = e.GameName, Label = e.Label, Mode = e.Mode, MapIds = e.MapIds, Enabled = e.Enabled
            });

        RefreshStats();
        SetProjectLoading(false);
        RefreshCommands();
        RefreshProjectProgress();
        _ = RefreshFontInfoAsync();
        _ = RefreshSavesAsync();
        _ = RefreshMapsAsync();
        try { _projectLoadCts?.Dispose(); if (ReferenceEquals(_projectLoadCts, cts)) _projectLoadCts = null; } catch { }
    }

    private void OnProjectSaveConflict(ProjectSaveConflict conflict)
    {
        var dispatcher = _uiDispatcher;
        if (dispatcher is null) return; // CLI/无 UI：ProjectStore 已记录警告并拒绝覆盖
        try { dispatcher.BeginInvoke(new Action(() => ShowProjectSaveConflict(conflict))); } catch { }
    }

    private void ShowProjectSaveConflict(ProjectSaveConflict conflict)
    {
        // 旧租约（例如冲突重载前的旧翻译）迟到的事件不再打扰当前项目。
        if (string.Equals(SelectedGame?.Id, conflict.GameId, StringComparison.Ordinal)
            && Project?.WriteOwnerId is { Length: > 0 } currentOwner
            && !string.IsNullOrEmpty(conflict.OwnerId)
            && !string.Equals(conflict.OwnerId, currentOwner, StringComparison.Ordinal))
        {
            GTBox.Core.Log.Warn($"忽略旧租约的存档冲突事件：{conflict.GameId} owner={conflict.OwnerId} current={currentOwner}");
            return;
        }
        var backup = string.IsNullOrWhiteSpace(conflict.ConflictCopyPath) ? "（外部版本备份副本未生成）" : conflict.ConflictCopyPath;
        var local = string.IsNullOrWhiteSpace(conflict.LocalCopyPath) ? "（本地候选备份未生成）" : conflict.LocalCopyPath;
        bool reload;
        try
        {
            reload = Ui.Confirm(
                $"检测到项目文件被其他程序修改（例如另一个 GTBox 或 CLI）。\n\n" +
                $"本次保存已中止，磁盘上的外部版本未被覆盖。\n外部版本备份：\n{backup}\n\n" +
                $"本次未保存的本地候选备份：\n{local}\n\n" +
                $"是否重新加载磁盘上的外部版本？\n选“取消”则保持当前界面；再次保存仍会被拒绝，避免覆盖外部修改。",
                "项目文件冲突");
        }
        catch { return; }
        if (reload && SelectedGame?.Id == conflict.GameId) ReloadSelectedProjectFromDisk(conflict.GameId);
    }

    private void ReloadSelectedProjectFromDisk(string gameId)
    {
        var game = SelectedGame;
        if (game is null || !string.Equals(game.Id, gameId, StringComparison.Ordinal)) return;
        try { Ui.DiscardPendingProjectEdits(); } catch { }
        try { _cts?.Cancel(); } catch { } // 停止仍以旧租约运行的翻译/提取，避免继续生成冲突快照
        var version = ++_projectLoadVersion;
        try { _projectLoadCts?.Cancel(); _projectLoadCts?.Dispose(); } catch { }
        var cts = new CancellationTokenSource();
        _projectLoadCts = cts;
        var loadBusy = AcquireBusy("项目加载");
        var previousLoadBusy = _projectLoadBusyLease;
        _projectLoadBusyLease = loadBusy;
        previousLoadBusy?.Dispose();
        _project = null;
        _justApplied = false;
        Segments.Clear();
        Backups.Clear();
        SaveBackups.Clear();
        OnPropertyChanged(nameof(Project));
        OnPropertyChanged(nameof(HasPatchBackup));
        SetProjectLoading(true);
        RefreshStats();
        RefreshCommands();
        var srcSnap = Settings.SourceLang;
        var tgtSnap = Settings.TargetLang;
        _projectLoadTask = LoadProjectCoreAsync(gameId, version, cts, srcSnap, tgtSnap, loadBusy);
    }
}
