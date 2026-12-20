using System.Net.Http;
using System.Windows.Input;
using System.IO;
using System.Text;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Runtime;
using GTBox.Core.Models;
using GTBox.Core.Maps;
using GTBox.Core.Saves;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

public interface IUiService
{
    string? PickFile(string filter, string title);
    string? PickFolder(string title);
    string? SaveFile(string filter, string defaultName, string title);
    bool Confirm(string message, string title = "确认");
    bool ConfirmPatch(string scope, PatchResult preview, IReadOnlyList<string> skipped) =>
        Confirm(string.Join("\n", preview.ChangedPaths.Concat(preview.Warnings).Concat(skipped)), scope);
    void Info(string message);
    void Error(string message);
    /// <summary>冲突后用户明确选择重新加载外部版本时，丢弃旧副本尚未触发的编辑防抖快照。</summary>
    void DiscardPendingProjectEdits() { }
    void OpenFolder(string path);
    void OpenUrl(string url);
}

public sealed partial class MainViewModel : INotifyPropertyChanged
{
    private readonly DispatcherTimer _timer;
    private CancellationTokenSource? _cts;
    private string _statusText = "就绪";
    private double _progressPercent;
    private string _busyText = "";
    private int _pageIndex;
    private GameEntry? _selectedGame;
    private TranslationProject? _project;
    private string _searchText = "";
    private int _filterIndex;
    private bool _retryFailed = true;
    private string _logText = "";
    // ── 目录扫描状态（仅扫描使用；与全局 Busy/ProgressPercent 分离）──
    private bool _isScanInProgress;
    private double _scanProgressPercent;
    private string _scanProgressText = "";
    private CancellationTokenSource? _scanCts;
    private long _scanGeneration;

    public MainViewModel(IUiService ui, bool loadProjectsInBackground = false)
    {
        Ui = ui;
        _loadProjectsInBackground = loadProjectsInBackground;
        _uiDispatcher = loadProjectsInBackground ? System.Windows.Application.Current?.Dispatcher : null;
        Settings = SettingsStore.Load();
        Backup.KeepCount = Math.Max(0, Settings.BackupKeepCount);
        Settings.LibrarySortMode = NormalizeLibrarySortMode(Settings.LibrarySortMode);
        Library.Load();
        Glossary.Load();
        ReloadGlossary();
        Cache.Load();
        RefreshStorageWarning();

        foreach (var g in OrderLibraryGames(Library.Games, LibrarySortMode))
            Games.Add(g);

        RebuildFilteredGames();

        AddGameCommand = new AsyncRelayCommand(AddGameAsync);
        AddFolderCommand = new AsyncRelayCommand(AddFolderAsync, () => !IsScanInProgress);
        CancelScanCommand = new RelayCommand(CancelScan, () => IsScanInProgress);
        RefreshCommand = new RelayCommand(Refresh);
        LaunchCommand = new RelayCommand(LaunchGame, () => SelectedGame != null);
        RemoveGameCommand = new AsyncRelayCommand(RemoveGameAsync, () => SelectedGame != null);
        OpenGameFolderCommand = new RelayCommand(() => { if (SelectedGame != null) Ui.OpenFolder(SelectedGame.RootDir); }, () => SelectedGame != null);
        OpenDataFolderCommand = new RelayCommand(() => Ui.OpenFolder(AppPaths.DataDir));
        ToggleFavoriteCommand = new RelayCommand(p => ToggleFavorite(p as GameEntry));
        ToggleHiddenCommand = new RelayCommand(p => ToggleHidden(p as GameEntry));
        PickUnityFontCommand = new RelayCommand(() =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "选择含中文的字体文件",
                Filter = "字体文件|*.ttf;*.otf|所有文件|*.*",
                CheckFileExists = true
            };
            if (dlg.ShowDialog() == true)
            {
                UnityCjkFontPath = dlg.FileName;
                Ui.Info("已选择字体：" + dlg.FileName + "\n\n下次安装或更新 XUnity 汉化包时会自动应用该字体。");
            }
        });
        ClearUnityFontCommand = new RelayCommand(() => UnityCjkFontPath = "");
        PickUnityTmpFontCommand = new RelayCommand(() =>
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = "选择 TMP 字体 bundle",
                Filter = "字体 bundle|*.bundle;*.unity3d;*|所有文件|*.*",
                CheckFileExists = true
            };
            if (dlg.ShowDialog() == true)
            {
                UnityTmpFontPath = dlg.FileName;
                Ui.Info("已选择 TMP 字体 bundle：" + dlg.FileName + "\n\n下次安装或更新 XUnity 汉化包时会自动应用该字体。");
            }
        });
        ClearUnityTmpFontCommand = new RelayCommand(() => UnityTmpFontPath = "");
        ExtractCommand = new AsyncRelayCommand(ExtractAsync, () => SelectedGame != null && !Busy && !IsProjectLoading);
        TrialCommand = new AsyncRelayCommand(TrialAsync, () => SelectedGame != null && !Busy && !IsProjectLoading);
        TranslateCommand = new AsyncRelayCommand(TranslateAsync, () => Project != null && !Busy);
        TranslateMapCommand = new AsyncRelayCommand(TranslateMapAsync, () => Project != null && SelectedMap != null && !Busy);
        TranslateMapRangeCommand = new AsyncRelayCommand(TranslateMapRangeAsync, () => Project != null && SelectedMap != null && !Busy);
        ApplyMapCommand = new AsyncRelayCommand(ApplyMapAsync, () => Project != null && SelectedMap != null && !Busy);
        TranslateToEndCommand = new AsyncRelayCommand(TranslateToEndAsync, () => Project != null && SelectedMap != null && !Busy);
        EnqueueCurrentCommand = new RelayCommand(() => EnqueueMaps(SelectedMap == null ? new List<int>() : new List<int> { SelectedMap.Id }, "当前地图"), () => SelectedMap != null);
        EnqueueRangeCommand = new RelayCommand(() => EnqueueRange(), () => SelectedMap != null);
        EnqueueToEndCommand = new RelayCommand(() => EnqueueToEnd(), () => SelectedMap != null);
        EnqueueAllCommand = new RelayCommand(() => EnqueueMaps(Maps.Select(m => m.Id), "全部地图"), () => Maps.Count > 0);
        EnqueueApplyCurrentCommand = new RelayCommand(() => EnqueueMaps(SelectedMap == null ? new List<int>() : new List<int> { SelectedMap.Id }, "回写当前地图", "apply"), () => SelectedMap != null);
        EnqueueApplyAllCommand = new RelayCommand(() => EnqueueMaps(Maps.Select(m => m.Id), "回写全部已翻", "apply"), () => Maps.Count > 0);
        StartQueueCommand = new AsyncRelayCommand(StartQueueAsync, () => TranslationQueue.Any(q => q.Status is "待处理" or "失败" or "已取消") && Project != null && !Busy);
        ClearQueueCommand = new RelayCommand(ClearQueue);
        StopCommand = new RelayCommand(() => Stop(), () => Busy);
        ApplyCommand = new AsyncRelayCommand(ApplyAsync, () => Project != null && !Busy);
        UndoPatchCommand = new AsyncRelayCommand(UndoPatchAsync, () => HasPatchBackup && !Busy);
        RestoreLatestCommand = new AsyncRelayCommand(RestoreLatestAsync, () => SelectedGame != null && !Busy);
        InstallOverlayCommand = new AsyncRelayCommand(InstallOverlayAsync, () => Project != null && !Busy);
        UninstallOverlayCommand = new AsyncRelayCommand(UninstallOverlayAsync, () => SelectedGame != null && !Busy);
        ExportJsonCommand = new AsyncRelayCommand(ExportJsonAsync, () => Project != null);
        TranslateAndExportJsonCommand = new AsyncRelayCommand(TranslateAndExportJsonAsync, () => Project != null && !Busy);
        ExportTranslatedJsonCommand = new AsyncRelayCommand(ExportAllTranslatedJsonAsync, () => Project != null);
        ExportCsvCommand = new AsyncRelayCommand(ExportCsvAsync, () => Project != null);
    ExportJsonLinesCommand = new AsyncRelayCommand(ExportJsonLinesAsync, () => Project != null);
    ExportSplitCommand = new AsyncRelayCommand(ExportSplitAsync, () => Project != null);
        ImportCommand = new AsyncRelayCommand(ImportAsync, () => Project != null);
        BackupSaveCommand = new AsyncRelayCommand(BackupSaveAsync, () => SelectedGame != null && !Busy);
        RemoveGlossaryCommand = new RelayCommand(p => RemoveGlossary(p as GlossaryEntry));
        AddGlossaryCommand = new RelayCommand(AddGlossary);
        SuggestGlossaryCommand = new AsyncRelayCommand(SuggestGlossaryAsync, () => Project != null && !Busy);
        AddAllSuggestionsCommand = new RelayCommand(AddAllSuggestions);
        ClearSuggestionsCommand = new RelayCommand(() => { GlossarySuggestions.Clear(); GlossaryCandidatesText = "候选：0 个"; StatusText = "已清空候选"; });
        GlossaryExportCommand = new RelayCommand(ExportGlossaryCsv);
        ClearGlossarySearchCommand = new RelayCommand(() => GlossarySearch = "");
        GlossaryImportCommand = new AsyncRelayCommand(ImportGlossaryCsvAsync);
        SaveGlossaryCommand = new RelayCommand(() => { Glossary.Save(); StatusText = "术语表已保存"; });
        ClearCacheCommand = new RelayCommand(ClearCache);
        TestProviderCommand = new AsyncRelayCommand(TestProviderAsync);
        FetchModelsCommand = new AsyncRelayCommand(FetchModelsAsync, () => !Busy);
        ApplyLanPresetCommand = new RelayCommand(ApplyLanPreset);
        CheckFontCommand = new AsyncRelayCommand(CheckFontAsync);
        PickFontCommand = new AsyncRelayCommand(PickFontAsync);
        ApplyFontCommand = new AsyncRelayCommand(ApplyFontAsync, () => SelectedGame != null && !Busy);
        RefreshSavesCommand = new AsyncRelayCommand(RefreshSavesAsync, () => SelectedGame != null && !Busy);
        ApplySaveCommand = new AsyncRelayCommand(ApplySaveAsync, () => SelectedSaveFile != null && !Busy);
        RestoreSaveCommand = new AsyncRelayCommand(RestoreSaveAsync, () => SelectedSaveFile != null && !Busy);
        FillSaveGoldCommand = new RelayCommand(FillSaveGold, () => SelectedSaveFile != null);
        FillSaveLevelsCommand = new RelayCommand(FillSaveLevels, () => SelectedSaveFile != null);
        FillSaveItemsCommand = new RelayCommand(FillSaveItems, () => SelectedSaveFile != null);
        RestoreSelectedSaveBackupCommand = new AsyncRelayCommand(RestoreSelectedSaveBackupAsync, () => SelectedSaveBackup != null && !Busy);
        CleanupSaveBackupsCommand = new RelayCommand(CleanupSaveBackups, () => SaveEditBackups.Count > 0);
        OpenSaveDirCommand = new RelayCommand(() => { if (SelectedSaveFile != null) Ui.OpenFolder(Path.GetDirectoryName(SelectedSaveFile.Path)!); }, () => SelectedSaveFile != null);
        PickSaveDirCommand = new AsyncRelayCommand(PickSaveDirAsync, () => SelectedGame != null);
        ApplyCheatCommand = new AsyncRelayCommand(ApplyCheatAsync, () => SelectedGame is { } g0 && (g0.EngineId is "mv" or "mz" || RgssCheats.Supports(g0)) && !Busy);
        RemoveCheatCommand = new AsyncRelayCommand(RemoveCheatAsync, () => SelectedGame is { } g1 && (g1.EngineId is "mv" or "mz" || RgssCheats.Supports(g1)) && !Busy);
        RemoveFontCommand = new AsyncRelayCommand(RemoveFontAsync, () => SelectedGame != null && !Busy);
        OpenProjectFolderCommand = new RelayCommand(() => Ui.OpenFolder(AppPaths.ProjectsDir));
        OpenLogFolderCommand = new RelayCommand(() => Ui.OpenFolder(AppPaths.LogsDir));
        InitExternalCommands();
        InitServerCommands();
        InitPckCommands();
        InitDuplicateCommands();
        InitCoverCommands();
        InitGlossaryExtra();
        InitGlossaryTools();
        InitDiagnostics();
        InitPortableRestore();
        InitXUnity();
        InitXUnityInstall();
        InitDataImport();
        InitGlossaryAudit();
        InitGlossaryCleanup();
        InitOverlay();
        InitUpdateCommands();
        InitWholePackCommand();
        BuildPipeline();
        RestoreLegacyPerfCommand = new RelayCommand(RestoreLegacyPerf);
        RestoreDefaultParamsCommand = new RelayCommand(RestoreDefaultParams);
        CloudPerfPresetCommand = new RelayCommand(ApplyCloudPreset);
        LocalGpuPresetCommand = new RelayCommand(ApplyLocalGpuPreset);

        // 旧版每700ms在 UI 线程重算流程/探测游戏目录（Twine 还会读文件头），持续造成卡顿。
        // 现在状态变化时由具体操作主动 RefreshStats/RefreshPipeline，不再后台轮询。
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        _timer.Tick += (_, _) => { if (Busy) OnPropertyChanged(nameof(StatsText)); };

        Log.Message += OnLog;
        ProjectSaveQueue.ConflictDetected += OnProjectSaveConflict;
        StatusText = $"已加载 {Games.Count} 个游戏 · 数据目录 {AppPaths.DataDir}";

        ScheduleAutoUpdateCheck();
        // 上次自动升级的结果：失败要明确告诉用户（而不是让人以为"更新失效了"）；
        // 成功也提示一下，让人知道确实升级了。放到窗口显示之后再弹。
        var pending = UpdateService.TakePendingReport();
        SetPendingReport(pending);
        if (!string.IsNullOrWhiteSpace(pending.Failure))
        {
            StatusText = "上次自动升级没有成功";
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() => Ui.Error(pending.Failure)));
        }
        else if (!string.IsNullOrWhiteSpace(pending.Success))
        {
            StatusText = $"已升级到 v{pending.Success}";
            Log.Info($"自动升级成功：v{pending.Success}");
        }
        if (!string.IsNullOrEmpty(Settings.LastGameId))
        {
            var lastId = Settings.LastGameId;
            // 大项目 JSON 同步解析可达数十 MB，不放在窗口构造前阻塞首帧；窗口显示后再恢复上次选中。
            void RestoreLast()
            {
                // 延后恢复期间用户可能已经自己点了别的游戏：绝不覆盖用户的新选择。
                if (SelectedGame is null) SelectedGame = Games.FirstOrDefault(g => g.Id == lastId);
            }
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher is null) RestoreLast();
            else dispatcher.BeginInvoke(new Action(RestoreLast), DispatcherPriority.ApplicationIdle);
        }
        // 封面收尾：库加载完成后，按设置自动在后台为已有但缺封面的条目补素材/图标封面（不阻塞首帧、不启动游戏）。
        // 候选与失败/已清除记忆由 Cover.cs 统一处理；默认 AutoCoverOnLaunch=true，关闭则完全不排启动补全。
        ScheduleStartupCoverBackfill();
    }

    /// <summary>扫描进行中（不包含其它 Busy 操作）；取消按钮与重复扫描限制都跟它联动。</summary>
    public bool IsScanInProgress
    {
        get => _isScanInProgress;
        private set
        {
            if (_isScanInProgress == value) return;
            _isScanInProgress = value;
            OnPropertyChanged();
            CancelScanCommand?.RaiseCanExecuteChanged();
            AddFolderCommand?.RaiseCanExecuteChanged();
        }
    }

    /// <summary>扫描代次：进度回调与收尾逻辑用它丢弃过期回调。</summary>
    public long ScanGeneration => Interlocked.Read(ref _scanGeneration);

    /// <summary>0–100，供 ProgressBar Value 绑定；结束前小于 100，成功收尾后为 100。</summary>
    public double ScanProgressPercent
    {
        get => _scanProgressPercent;
        private set
        {
            if (Math.Abs(_scanProgressPercent - value) < 0.0001) return;
            _scanProgressPercent = value;
            OnPropertyChanged();
        }
    }

    /// <summary>供扫描进度文本绑定，例如“扫描中 12/48 个目录 · 已发现 3 个游戏 · 当前: …”。</summary>
    public string ScanProgressText
    {
        get => _scanProgressText;
        private set
        {
            if (_scanProgressText == value) return;
            _scanProgressText = value;
            OnPropertyChanged();
        }
    }

    /// <summary>取消当前目录扫描；非扫描期间 CanExecute 为 false。</summary>
    public RelayCommand CancelScanCommand { get; }

    private void CancelScan()
    {
        var cts = _scanCts;
        if (cts is null || !IsScanInProgress) return;
        try { cts.Cancel(); }
        catch (ObjectDisposedException) { /* 扫描刚好收尾 */ }
        ScanProgressText = "正在取消扫描…";
    }

    private void ApplyScanProgress(ScanProgress p)
    {
        ScanProgressPercent = Math.Clamp(p.Percent, 0, 100);
        if (p.Percent >= 100)
        {
            ScanProgressText = p.Message;
            return;
        }
        var current = string.IsNullOrEmpty(p.CurrentDir) ? "" : " · 当前: " + p.CurrentDir;
        ScanProgressText = $"扫描中 {p.DirectoriesScanned}/{p.DirectoriesScanned + p.PendingDirectories} 个目录 · 已发现 {p.GamesFound} 个游戏{current}";
    }

    /// <summary>
    /// 扫描进度转发：有 UI 同步上下文时 Post 回 UI 线程（不阻塞后台扫描）；
    /// 无同步上下文（命令行/无界面自测）时同步应用，保证回调顺序且收尾状态不会被迟到回调覆盖。
    /// </summary>
    private sealed class ScanProgressSink : IProgress<ScanProgress>
    {
        private readonly SynchronizationContext? _sync;
        private readonly Action<ScanProgress> _apply;

        public ScanProgressSink(SynchronizationContext? sync, Action<ScanProgress> apply)
        {
            _sync = sync;
            _apply = apply;
        }

        public void Report(ScanProgress value)
        {
            if (_sync is null) _apply(value);
            else _sync.Post(_ => _apply(value), null);
        }
    }

    public IUiService Ui { get; }
    public AppSettings Settings { get; private set; }
    public LibraryStore Library { get; } = new();
    public GlossaryStore Glossary { get; } = new();
    public TranslationCache Cache { get; } = new();
    public BackupService Backup { get; } = new();

    /// <summary>备份占用文案（份数 · 去重后大小）。</summary>
    public string BackupUsageText
    {
        get => _backupUsageText;
        set { _backupUsageText = value; OnPropertyChanged(); }
    }
    private string _backupUsageText = "暂无备份";

    public ObservableCollection<GameEntry> Games { get; } = new();
    public ObservableCollection<GameEntry> FilteredGames { get; } = new();
    public ObservableCollection<Segment> Segments { get; } = new();
    public ObservableCollection<string> LogLines { get; } = new();

    /// <summary>候选区是否展开（扫描完自动展开）。</summary>
    public bool GlossaryCandidatesOpen
    {
        get => _glossaryCandidatesOpen;
        set { _glossaryCandidatesOpen = value; OnPropertyChanged(); }
    }
    private bool _glossaryCandidatesOpen;

    /// <summary>候选数量文案，显示在工具栏旁边。</summary>
    public string GlossaryCandidatesText
    {
        get => _glossaryCandidatesText;
        set { _glossaryCandidatesText = value; OnPropertyChanged(); }
    }
    private string _glossaryCandidatesText = "候选：0 个";
    public ObservableCollection<BackupManifest> Backups { get; } = new();
    public ObservableCollection<SaveBackupInfo> SaveBackups { get; } = new();
    public ObservableCollection<GlossaryEntry> GlossaryEntries { get; } = new();
    public ObservableCollection<GlossaryEntry> FilteredGlossary { get; } = new();

    /// <summary>当前筛选下表格里的行数（术语表空态用；只有它变化时界面才需要重算可见性）。</summary>
    public int GlossaryRowCount => FilteredGlossary.Count;

    private int _glossarySelectedCount;

    /// <summary>术语表表格当前选中了多少行（纯界面状态，由表格 SelectionChanged 回调）。</summary>
    public int GlossarySelectedCount
    {
        get => _glossarySelectedCount;
        private set
        {
            if (_glossarySelectedCount == value) return;
            _glossarySelectedCount = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasGlossarySelection));
        }
    }

    /// <summary>选中行后批量操作条才出现；没选中任何行时隐藏。</summary>
    public bool HasGlossarySelection => _glossarySelectedCount > 0;

    /// <summary>表格选中行数变化时由界面回调（只维护界面状态，不碰任何业务逻辑）。</summary>
    public void SetGlossarySelectionCount(int count) => GlossarySelectedCount = Math.Max(0, count);

    private string _glossarySearch = "";
    public string GlossarySearch
    {
        get => _glossarySearch;
        set { _glossarySearch = value; OnPropertyChanged(); ScheduleGlossarySearchFilter(); }
    }

    public string[] GlossaryScopeFilterOptions { get; } = { "全部范围", "全局", "本游戏" };
    public string[] GlossaryStatusFilterOptions { get; } = { "全部状态", "启用", "停用" };

    public int GlossaryScopeFilterIndex
    {
        get => Settings.GlossaryScopeFilter switch { "global" => 1, "game" => 2, _ => 0 };
        set
        {
            Settings.GlossaryScopeFilter = value switch { 1 => "global", 2 => "game", _ => "all" };
            OnPropertyChanged();
            SaveSettingsDebounced();
            ApplyGlossaryFilter();
        }
    }

    public int GlossaryStatusFilterIndex
    {
        get => Settings.GlossaryStatusFilter switch { "enabled" => 1, "disabled" => 2, _ => 0 };
        set
        {
            Settings.GlossaryStatusFilter = value switch { 1 => "enabled", 2 => "disabled", _ => "all" };
            OnPropertyChanged();
            SaveSettingsDebounced();
            ApplyGlossaryFilter();
        }
    }

    /// <summary>只填了原文的条目不生效，要明确告诉用户。</summary>
    public string GlossaryIncompleteText
    {
        get
        {
            var n = GlossaryEntries.Count(e => e.Incomplete);
            return n == 0 ? "" : $"{n} 条只填了原文、没有译文，这些不会生效";
        }
    }

    /// <summary>0 = 本游戏术语；1 = 通用（手动添加、对本游戏 + 所有游戏生效）。</summary>
    public int GlossaryTabIndex
    {
        get => _glossaryTabIndex;
        private set
        {
            if (_glossaryTabIndex == value) return;
            _glossaryTabIndex = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsGameTab));
            OnPropertyChanged(nameof(IsGlobalTab));
            OnPropertyChanged(nameof(GlossaryTabHint));
            ApplyGlossaryFilter();
        }
    }
    private int _glossaryTabIndex;

    public bool IsGameTab
    {
        get => _glossaryTabIndex == 0;
        set { if (value) GlossaryTabIndex = 0; }
    }

    public bool IsGlobalTab
    {
        get => _glossaryTabIndex == 1;
        set { if (value) GlossaryTabIndex = 1; }
    }

    public string GameTabText => $"本游戏术语（{GameScopeCount}）";
    public string GlobalTabText => $"通用术语（{GlobalScopeCount}）";
    public int GameScopeCount => SelectedGame is null
        ? 0
        : Glossary.Entries.Count(e => !string.IsNullOrEmpty(e.GameId) && e.GameId == SelectedGame.Id);
    public int GlobalScopeCount => Glossary.Entries.Count(e => string.IsNullOrEmpty(e.GameId));

    public string GlossaryTabHint => _glossaryTabIndex == 0
        ? (SelectedGame is null
            ? "先在游戏库选一个游戏，本游戏术语才会显示"
            : "只对当前游戏生效：这个名字在别的游戏里不用改")
        : "手动添加的通用译法：对所有游戏都生效（本游戏里的同名术语优先）";

    /// <summary>术语表空态标题：区分“没有游戏/该页签暂无术语/筛选无结果”。</summary>
    public string GlossaryEmptyTitle
    {
        get
        {
            if (_glossaryTabIndex == 0 && SelectedGame is null) return "还没有选择游戏";
            var hasAnyInTab = _glossaryTabIndex == 0 ? GameScopeCount > 0 : GlobalScopeCount > 0;
            if (hasAnyInTab && GlossaryRowCount == 0) return "当前筛选没有匹配的术语";
            return _glossaryTabIndex == 0 ? "本游戏还没有专属术语" : "还没有通用术语";
        }
    }

    /// <summary>术语表空态说明：区分真正为空和筛选无结果，并给下一步。</summary>
    public string GlossaryEmptyBody
    {
        get
        {
            if (_glossaryTabIndex == 0 && SelectedGame is null)
                return "先在左侧游戏库选择一个游戏，再扫描名词或手动新增本游戏专属术语。";
            var hasAnyInTab = _glossaryTabIndex == 0 ? GameScopeCount > 0 : GlobalScopeCount > 0;
            if (hasAnyInTab && GlossaryRowCount == 0)
                return "试试清空搜索，或把状态筛选改为「全部状态」。也可以直接新增术语。";
            return _glossaryTabIndex == 0
                ? "扫描名词可以自动找出人名、地名、专有名词，也可以手动新增；这里只对当前游戏生效。"
                : "手动添加通用译法，对所有游戏生效（本游戏里的同名术语优先）；也可以先扫描候选。";
        }
    }

    /// <summary>切换作用域后刷新计数。</summary>
    private void RefreshGlossaryCounts()
    {
        OnPropertyChanged(nameof(GameScopeCount));
        OnPropertyChanged(nameof(GlobalScopeCount));
        OnPropertyChanged(nameof(GameTabText));
        OnPropertyChanged(nameof(GlobalTabText));
        OnPropertyChanged(nameof(GlossaryTabHint));
        OnPropertyChanged(nameof(GlossaryEmptyTitle));
        OnPropertyChanged(nameof(GlossaryEmptyBody));
    }

    /// <summary>自测用：强制重算过滤器。</summary>
    public void ApplyGlossaryFilterNow() => ApplyGlossaryFilter();

    private void ApplyGlossaryFilter()
    {
        // 作用域由顶部两个 tab 决定："本游戏术语" 只看当前游戏，"通用术语" 只看全局
        var scope = _glossaryTabIndex == 0 ? "game" : "global";
        bool? enabled = GlossaryStatusFilterIndex switch { 1 => true, 2 => false, _ => null };
        FilteredGlossary.Clear();
        foreach (var e in GlossaryFilter.Apply(GlossaryEntries, GlossarySearch, scope, enabled, SelectedGame?.Id))
            FilteredGlossary.Add(e);
        OnPropertyChanged(nameof(GlossaryIncompleteText));
        OnPropertyChanged(nameof(GlossaryRowCount));
        OnPropertyChanged(nameof(GlossaryEmptyTitle));
        OnPropertyChanged(nameof(GlossaryEmptyBody));
        RefreshGlossaryCounts();
    }
    public ObservableCollection<GlossarySuggestionRow> GlossarySuggestions { get; } = new();

    public RelayCommand AddGlossaryCommand { get; }
    public AsyncRelayCommand SuggestGlossaryCommand { get; }
    public RelayCommand AddAllSuggestionsCommand { get; }
    public RelayCommand ClearSuggestionsCommand { get; }
    public RelayCommand GlossaryExportCommand { get; }
    public RelayCommand ClearGlossarySearchCommand { get; }
    public AsyncRelayCommand GlossaryImportCommand { get; }
    public AsyncRelayCommand AddGameCommand { get; }
    public AsyncRelayCommand AddFolderCommand { get; }
    public RelayCommand RefreshCommand { get; }
    public RelayCommand LaunchCommand { get; }
    public AsyncRelayCommand RemoveGameCommand { get; }
    public RelayCommand OpenGameFolderCommand { get; }
    public RelayCommand OpenDataFolderCommand { get; }
    /// <summary>切换收藏并保存；参数为 GameEntry（传库外副本时按 Id 定位库内对象）。</summary>
    public RelayCommand ToggleFavoriteCommand { get; }
    /// <summary>切换隐藏并保存；参数为 GameEntry（传库外副本时按 Id 定位库内对象）。</summary>
    public RelayCommand ToggleHiddenCommand { get; }

    /// <summary>选 Unity 中文字体（TTF/OTF）。</summary>
    public RelayCommand PickUnityFontCommand { get; }
    /// <summary>清除 Unity 中文字体设置。</summary>
    public RelayCommand ClearUnityFontCommand { get; }
    /// <summary>选 TMP 字体 bundle（TextMeshPro 游戏用）。</summary>
    public RelayCommand PickUnityTmpFontCommand { get; }
    /// <summary>清除 TMP 字体设置。</summary>
    public RelayCommand ClearUnityTmpFontCommand { get; }
    public RelayCommand OpenProjectFolderCommand { get; }
    public RelayCommand OpenLogFolderCommand { get; }
    public AsyncRelayCommand ExtractCommand { get; }
    public AsyncRelayCommand TrialCommand { get; }
    public AsyncRelayCommand TranslateCommand { get; }
    public AsyncRelayCommand TranslateMapCommand { get; }
    public AsyncRelayCommand TranslateMapRangeCommand { get; }
    public AsyncRelayCommand ApplyMapCommand { get; }
    public AsyncRelayCommand TranslateToEndCommand { get; }
    public RelayCommand EnqueueCurrentCommand { get; }
    public RelayCommand EnqueueRangeCommand { get; }
    public RelayCommand EnqueueToEndCommand { get; }
    public RelayCommand EnqueueAllCommand { get; }
    public RelayCommand EnqueueApplyCurrentCommand { get; }
    public RelayCommand EnqueueApplyAllCommand { get; }
    public AsyncRelayCommand StartQueueCommand { get; }
    public RelayCommand ClearQueueCommand { get; }
    public RelayCommand StopCommand { get; }
    public AsyncRelayCommand ApplyCommand { get; }
    public bool HasPatchBackup => Project?.LastPatchBackupId is string id && Backups.Any(b => b.Id == id);
    public AsyncRelayCommand UndoPatchCommand { get; }
    public AsyncRelayCommand RestoreLatestCommand { get; }
    public AsyncRelayCommand InstallOverlayCommand { get; }
    public AsyncRelayCommand UninstallOverlayCommand { get; }
    public AsyncRelayCommand ExportJsonCommand { get; }
    public AsyncRelayCommand TranslateAndExportJsonCommand { get; private set; } = null!;
    public AsyncRelayCommand ExportTranslatedJsonCommand { get; private set; } = null!;
    public AsyncRelayCommand ExportCsvCommand { get; }
    public AsyncRelayCommand ExportJsonLinesCommand { get; }
    public AsyncRelayCommand ExportSplitCommand { get; }
    public AsyncRelayCommand ImportCommand { get; }
    public AsyncRelayCommand BackupSaveCommand { get; }
    public RelayCommand RemoveGlossaryCommand { get; }
    public RelayCommand SaveGlossaryCommand { get; }
    public RelayCommand ClearCacheCommand { get; }
    public AsyncRelayCommand TestProviderCommand { get; }
    public AsyncRelayCommand FetchModelsCommand { get; }
    public RelayCommand ApplyLanPresetCommand { get; }
    public ObservableCollection<string> ModelOptions { get; } = new();
    public AsyncRelayCommand CheckFontCommand { get; }
    public AsyncRelayCommand PickFontCommand { get; }
    public AsyncRelayCommand ApplyFontCommand { get; }
    public AsyncRelayCommand RemoveFontCommand { get; }
    public AsyncRelayCommand RefreshSavesCommand { get; }
    public AsyncRelayCommand ApplySaveCommand { get; }
    public AsyncRelayCommand RestoreSaveCommand { get; }
    public RelayCommand FillSaveGoldCommand { get; }
    public RelayCommand FillSaveLevelsCommand { get; }
    public RelayCommand FillSaveItemsCommand { get; }
    public AsyncRelayCommand RestoreSelectedSaveBackupCommand { get; }
    public RelayCommand CleanupSaveBackupsCommand { get; }
    public RelayCommand OpenSaveDirCommand { get; }
    public AsyncRelayCommand PickSaveDirCommand { get; }
    public AsyncRelayCommand ApplyCheatCommand { get; }
    public AsyncRelayCommand RemoveCheatCommand { get; }

    // ───────────── 基础状态 ─────────────

    public int PageIndex
    {
        get => _pageIndex;
        set { if (_pageIndex == value) return; _pageIndex = value; OnPropertyChanged(); }
    }

    public string StatusText
    {
        get => _statusText;
        set { _statusText = value; OnPropertyChanged(); }
    }

    private readonly System.Diagnostics.Stopwatch _busyWatch = new();
    private System.Windows.Threading.DispatcherTimer? _busyTimer;

    /// <summary>忙的时候显示"已用时 X 秒"，慢请求也不会让人以为卡死。</summary>
    public string BusyElapsedText
    {
        get => _busyElapsedText;
        private set { _busyElapsedText = value; OnPropertyChanged(); }
    }
    private string _busyElapsedText = "";

    private void StartBusyHeartbeat()
    {
        _busyWatch.Restart();
        var app = System.Windows.Application.Current;
        if (app is null) return;      // 自测 / 命令行没有 UI 计时器
        _busyTimer ??= new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _busyTimer.Tick -= OnBusyTick;
        _busyTimer.Tick += OnBusyTick;
        _busyTimer.Start();
    }

    private void StopBusyHeartbeat()
    {
        _busyWatch.Stop();
        _busyTimer?.Stop();
        BusyElapsedText = "";
    }

    private void OnBusyTick(object? sender, EventArgs e)
    {
        var s = _busyWatch.Elapsed.TotalSeconds;
        BusyElapsedText = s < 60 ? $"已用时 {s:0} 秒" : $"已用时 {(int)s / 60} 分 {s % 60:0} 秒";
    }

    public string BusyText
    {
        get => _busyText;
        set
        {
            // 仍有租约/旧式持有者时忽略清空：旧代码“先结束者”的 BusyText="" 不应覆盖
            // 仍活跃的更新/翻译等操作的进度文案；最后一个持有者释放时会统一清空。
            if (string.IsNullOrEmpty(value) && Busy) return;
            _busyText = value;
            OnPropertyChanged();
        }
    }

    public double ProgressPercent
    {
        get => _progressPercent;
        set
        {
            // 忙碌中若还有其它持有者，忽略“清零”写入：先结束的操作（尤其旧 partial 的 finally 清理）
            // 不能把仍在运行的下载/翻译进度清零。唯一持有者仍可正常清零（如队列切换到下一条）；
            // 最后一个持有者释放时 Busy 已为 false，由 OnBusyLeaseStateChanged(false) 统一归零。
            // 多持有者并存时确需开启新进度，或进度回调需回退到 0，分别调用 ResetProgress()/ReportProgress()。
            if (value == 0 && HasConcurrentBusyHolder) return;
            ApplyProgressPercent(value);
        }
    }

    /// <summary>
    /// 是否仍有除当前写进度者之外的忙碌持有者（具名租约或旧式 Busy 计数）。
    /// 仅一个持有者时允许写 0（如队列换下一条从头开始）；多个持有者并存时禁止互相清零。
    /// </summary>
    private bool HasConcurrentBusyHolder
    {
        get
        {
            lock (_busySync) return _busyLeases.Count + _legacyBusyDepth > 1;
        }
    }

    /// <summary>显式把全局进度重置为 0，供已确认开始新进度的操作绕过并发忙碌清零保护。</summary>
    public void ResetProgress() => ApplyProgressPercent(0);

    /// <summary>
    /// 进度回调专用写入：允许在忙碌中把进度回退/重置为 0（例如下载重试），
    /// 不受 <see cref="ProgressPercent"/> setter 的并发清零保护拦截。
    /// </summary>
    public void ReportProgress(double value) => ApplyProgressPercent(value);

    private void ApplyProgressPercent(double value)
    {
        _progressPercent = value;
        OnPropertyChanged(nameof(ProgressPercent));
        OnPropertyChanged(nameof(ProgressIndeterminate));
    }

    /// <summary>最新一行运行日志：翻译过程中在进度条下面滚动显示。</summary>
    public string LastLogLine
    {
        get => _lastLogLine;
        private set { _lastLogLine = value; OnPropertyChanged(); }
    }
    private string _lastLogLine = "";

    public string LogText
    {
        get => _logText;
        set { _logText = value; OnPropertyChanged(); }
    }

    public string SearchText
    {
        get => _searchText;
        set { _searchText = value; OnPropertyChanged(); RebuildFilteredGames(); }
    }

    public int FilterIndex
    {
        get => _filterIndex;
        set { _filterIndex = value; OnPropertyChanged(); ApplyFilter(); }
    }

    public bool RetryFailed
    {
        get => _retryFailed;
        set { _retryFailed = value; OnPropertyChanged(); }
    }

    public string GameCountText => $"共 {Games.Count} 个游戏";

    public string StatsText => Project is null
        ? "尚未提取文本"
        : $"总计 {Project.Total} · 已翻译 {Project.DoneCount} · 待翻译 {Project.PendingCount} · 失败 {Project.FailedCount}";

    // ───────────── 游戏选择 ─────────────

    public GameEntry? SelectedGame
    {
        get => _selectedGame;
        set
        {
            if (ReferenceEquals(_selectedGame, value)) return;
            if (_loadProjectsInBackground && _uiDispatcher is not null)
            {
                BeginBackgroundSelect(value);
                return;
            }
            _selectedGame = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasGame));
            OnPropertyChanged(nameof(GameTitle));
            OnPropertyChanged(nameof(GameEngineText));
            OnPropertyChanged(nameof(GamePath));
            OnPropertyChanged(nameof(CoverImagePath));
            Settings.LastGameId = value?.Id ?? "";
            SaveSettingsDebounced();
            LoadProjectForSelected();
            RefreshCommands();
            _ = RefreshFontInfoAsync();
            _ = RefreshSavesAsync();
            _ = RefreshMapsAsync();
            RefreshCheatStatus();
            ApplyGlossaryFilter();
            OnPropertyChanged(nameof(CoverStatus));
            OnPropertyChanged(nameof(CoverSourceText));
            // 运行按钮文案跟运行方式有关（注入/嵌入/CDP），换游戏要刷新
            OnPropertyChanged(nameof(RunHostLabel));
        }
    }

    public bool HasGame => SelectedGame != null;
    public string GameTitle => SelectedGame?.DisplayTitle ?? "未选择游戏";
    public string GameEngineText => SelectedGame is null ? "" :
        $"{SelectedGame.EngineName}" + (EngineCatalog.Get(SelectedGame.EngineId).CanPatch ? " · 支持回写" : " · 只读");
    public string GamePath => SelectedGame?.RootDir ?? "";
    public string CoverImagePath => SelectedGame?.CoverPath ?? "";

    private void LoadProjectForSelected()
    {
        _project = null;
        _justApplied = false;
        Segments.Clear();
        Backups.Clear();
        SaveBackups.Clear();
        OnPropertyChanged(nameof(HasPatchBackup));
        if (SelectedGame is null) { OnPropertyChanged(nameof(Project)); RefreshStats(); return; }

        _project = ProjectStore.Load(SelectedGame.Id);
        if (_project != null)
        {
            if (_project.Segments.Count == 0) _project = null;
            else
            {
                Settings.SourceLang = _project.SourceLang;
                Settings.TargetLang = _project.TargetLang;
                OnPropertyChanged(nameof(SelectedSourceLang));
                OnPropertyChanged(nameof(SelectedTargetLang));
            }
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
    }

    public TranslationProject? Project
    {
        get => _project;
        internal set
        {
            _project = value;
            _justApplied = false;
            RefreshPipeline();
            OnPropertyChanged();
            ApplyFilter();
            RefreshLanguageHistogram();
            RefreshStats();
            // 项目换了以后按钮可用性会变（比如「字幕启动」要求有译文），这里刷新一次，
            // 否则要等切换游戏才解禁
            RefreshCommands();
        }
    }

    // ───────────── 语言 / 引擎选择 ─────────────

    public List<LangOption> SourceOptions => Languages.SourceOptions();
    public List<LangOption> TargetOptions => Languages.TargetOptions();

    public LangOption? SelectedSourceLang
    {
        get => SourceOptions.FirstOrDefault(x => x.Code == Settings.SourceLang) ?? SourceOptions.First();
        set
        {
            if (value is null) return;
            Settings.SourceLang = value.Code;
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }

    public LangOption? SelectedTargetLang
    {
        get => TargetOptions.FirstOrDefault(x => x.Code == Settings.TargetLang) ?? TargetOptions[0];
        set
        {
            if (value is null) return;
            Settings.TargetLang = value.Code;
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }

    public List<ProviderItem> ProviderOptions { get; } = TranslationProviders.Catalog
        .Select(c => new ProviderItem(c.Id, c.Name, c.Description)).ToList();

    public ProviderItem? SelectedProvider
    {
        get => ProviderOptions.FirstOrDefault(x => x.Id == Settings.ProviderId) ?? ProviderOptions[0];
        set
        {
            if (value is null) return;
            Settings.ProviderId = value.Id;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ApiKey));
            OnPropertyChanged(nameof(BaseUrl));
            OnPropertyChanged(nameof(ModelName));
            OnPropertyChanged(nameof(ProviderDisableThinking));
            OnPropertyChanged(nameof(ProviderExtra));
            OnPropertyChanged(nameof(MaxTokens));
            OnPropertyChanged(nameof(PromptPricePerMillion));
            OnPropertyChanged(nameof(CompletionPricePerMillion));
            OnPropertyChanged(nameof(ProviderEnabled));
            OnPropertyChanged(nameof(FallbackChainSummaryText));
            SaveSettingsDebounced();
        }
    }

    public sealed record ProviderItem(string Id, string Name, string Description)
    {
        public override string ToString() => Name;
    }

    public string ApiKey
    {
        get => Settings.GetProvider(Settings.ProviderId).ApiKey;
        set { Settings.GetProvider(Settings.ProviderId).ApiKey = value; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    /// <summary>该引擎是否允许作为备用回退引擎（H4 FallbackProvider.BuildPlan 会跳过 Enabled=false 的引擎；不影响手动选为主引擎）。</summary>
    public bool ProviderEnabled
    {
        get => Settings.GetProvider(Settings.ProviderId).Enabled;
        set
        {
            if (Settings.GetProvider(Settings.ProviderId).Enabled == value) return;
            Settings.GetProvider(Settings.ProviderId).Enabled = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FallbackChainSummaryText));
            SaveSettingsDebounced();
        }
    }

    public string BaseUrl
    {
        get => Settings.GetProvider(Settings.ProviderId).BaseUrl;
        set { Settings.GetProvider(Settings.ProviderId).BaseUrl = value; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    public string ModelName
    {
        get => Settings.GetProvider(Settings.ProviderId).Model;
        set { Settings.GetProvider(Settings.ProviderId).Model = value; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    public bool ProviderDisableThinking
    {
        get => Settings.GetProvider(Settings.ProviderId).DisableThinking;
        set
        {
            Settings.GetProvider(Settings.ProviderId).DisableThinking = value;
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }

    public string ProviderExtra
    {
        get => Settings.GetProvider(Settings.ProviderId).Extra;
        set
        {
            Settings.GetProvider(Settings.ProviderId).Extra = value;
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }

    public int TimeoutSeconds
    {
        get => Settings.TimeoutSeconds;
        set
        {
            Settings.TimeoutSeconds = Math.Clamp(value, 5, 600);
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }

    /// <summary>每次请求最多送多少条（0 = 自动）。调小 = 单请求更快回来，请求数变多。</summary>
    public int BatchSize
    {
        get => Settings.BatchOverride;
        set
        {
            Settings.BatchOverride = Math.Clamp(value, 0, 200);
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }

    public RelayCommand RestoreLegacyPerfCommand { get; private set; } = null!;

    /// <summary>恢复默认翻译参数（不动 API Key / 接口地址 / 模型 / 引擎选择）。</summary>
    public RelayCommand RestoreDefaultParamsCommand { get; private set; } = null!;

    private void RestoreDefaultParams()
    {
        if (!Ui.Confirm("把翻译参数恢复成默认值？\n\n" +
                        "会重置：并发、每批条数、每批字符、请求超时、最大输出 tokens、关闭思考、额外参数。\n" +
                        "不会动：API Key、接口地址、模型、引擎选择。")) return;
        Settings.Concurrency = 8;
        Settings.BatchOverride = 1;
        Settings.TimeoutSeconds = 120;
        var p = Settings.GetProvider(Settings.ProviderId);
        p.MaxCharsPerRequest = 12000;
        p.MaxTokens = 2048;
        p.DisableThinking = false;
        p.Extra = "";
        NotifyPerfChanged();
        OnPropertyChanged(string.Empty);
        StatusText = "已恢复默认翻译参数（API Key / 接口地址 / 模型未改动）";
    }
    public RelayCommand CloudPerfPresetCommand { get; private set; } = null!;
    public RelayCommand LocalGpuPresetCommand { get; private set; } = null!;

    /// <summary>一键回到 v1.43 的翻译参数，用来对比"是不是新默认值更慢"。</summary>
    private void RestoreLegacyPerf()
    {
        Settings.Concurrency = 3;
        Settings.BatchOverride = 12;
        var p2 = Settings.GetProvider(Settings.ProviderId);
        p2.MaxCharsPerRequest = 2500;
        p2.MaxTokens = 512;
        NotifyPerfChanged();
        Ui.Info("已恢复旧版参数：并发 3、每批 12 条、2500 字符、512 tokens。\n" +
                "如果这样仍然比旧版慢，请把日志里的「请求统计」那行发我。");
    }

    /// <summary>云端（DeepSeek 等）推荐参数：并发高、批次大。</summary>
    private void ApplyCloudPreset()
    {
        Settings.Concurrency = 10;
        Settings.BatchOverride = 16;
        var p2 = Settings.GetProvider(Settings.ProviderId);
        p2.MaxCharsPerRequest = 12000;
        p2.MaxTokens = 2048;
        NotifyPerfChanged();
        Ui.Info("已套用云端推荐：并发 10、每批 16 条、12000 字符、2048 tokens。\n本地小模型请不要用这套。");
    }

    /// <summary>本地显卡（Tesla P4 / 小显存）实测最快的一组：并发 4、每批 16 条。</summary>
    private void ApplyLocalGpuPreset()
    {
        Settings.Concurrency = 4;
        Settings.BatchOverride = 16;
        var p2 = Settings.GetProvider(Settings.ProviderId);
        p2.MaxCharsPerRequest = 12000;
        p2.MaxTokens = 1024;
        NotifyPerfChanged();
        Ui.Info("已套用本地显卡推荐：并发 4、每批 16 条、12000 字符、1024 tokens。\n\n" +
                "实测（Tesla P4 + 4B 模型，30 条）：每批 1 条 340 秒 → 每批 16 条 + 并发 4 只要 16 秒。\n" +
                "如果你用的是思考型模型（名字带 thinking / reasoner），输出容易被思考吃光，\n" +
                "GTBox 会自动把 max_tokens 翻倍重试；也可以在设置里勾「关闭思考」。");
    }

    private void NotifyPerfChanged()
    {
        OnPropertyChanged(nameof(Concurrency));
        OnPropertyChanged(nameof(BatchSize));
        OnPropertyChanged(nameof(MaxCharsPerRequest));
        OnPropertyChanged(nameof(MaxTokens));
        SaveSettingsDebounced();
    }

    /// <summary>每次请求最多送多少字符（对速度影响最大：太小=请求数暴涨）。</summary>
    public int MaxCharsPerRequest
    {
        get => Settings.GetProvider(Settings.ProviderId).MaxCharsPerRequest;
        set
        {
            Settings.GetProvider(Settings.ProviderId).MaxCharsPerRequest = Math.Clamp(value, 200, 48000);
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }

    public int MaxTokens
    {
        get => Settings.GetProvider(Settings.ProviderId).MaxTokens;
        set
        {
            Settings.GetProvider(Settings.ProviderId).MaxTokens = Math.Clamp(value, 0, 65536);
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }

    /// <summary>允许 xunity --install 自动装 BepInEx 6（IL2CPP 需要）。</summary>
    public bool AllowIl2CppAutoInstall
    {
        get => Settings.AllowIl2CppAutoInstall;
        set { Settings.AllowIl2CppAutoInstall = value; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    /// <summary>内嵌分辨率策略：follow=跟随宿主面板 / fixed=固定宽高。</summary>
    public bool EmbedFollowPanel
    {
        get => !string.Equals(Settings.EmbedLaunchMode, "fixed", StringComparison.OrdinalIgnoreCase);
        set { Settings.EmbedLaunchMode = value ? "follow" : "fixed"; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    /// <summary>内嵌固定宽度（物理像素）。</summary>
    public int EmbedFixedWidth
    {
        get => Settings.EmbedFixedWidth;
        set { Settings.EmbedFixedWidth = Math.Clamp(value, 320, 7680); OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    /// <summary>内嵌固定高度（物理像素）。</summary>
    public int EmbedFixedHeight
    {
        get => Settings.EmbedFixedHeight;
        set { Settings.EmbedFixedHeight = Math.Clamp(value, 200, 4320); OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    /// <summary>嵌入时若游戏不是 DPI 感知进程，按逻辑像素设窗口（默认开）。</summary>
    public bool EmbedFixDpiScaling
    {
        get => Settings.EmbedFixDpiScaling;
        set { Settings.EmbedFixDpiScaling = value; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    /// <summary>人工校准：水平偏移（像素）。</summary>
    public int EmbedCalibrationOffsetX
    {
        get => Settings.EmbedCalibrationOffsetX;
        set { Settings.EmbedCalibrationOffsetX = Math.Clamp(value, -400, 400); OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    /// <summary>人工校准：垂直偏移（像素）。</summary>
    public int EmbedCalibrationOffsetY
    {
        get => Settings.EmbedCalibrationOffsetY;
        set { Settings.EmbedCalibrationOffsetY = Math.Clamp(value, -400, 400); OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    /// <summary>人工校准：缩放百分比（100=不缩放）。</summary>
    public int EmbedCalibrationScalePercent
    {
        get => Settings.EmbedCalibrationScalePercent;
        set { Settings.EmbedCalibrationScalePercent = Math.Clamp(value, 50, 200); OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    /// <summary>把设置页上的校准值存成"当前选中游戏专用"（不影响别的游戏）。</summary>
    public RelayCommand SaveCalibrationToGameCommand => _saveCalib ??= new RelayCommand(() =>
    {
        if (SelectedGame is null) { Ui.Info("先在左栏选一个游戏。"); return; }
        Settings.SetEmbedCalibration(SelectedGame.Id, new EmbedCalibration
        {
            OffsetX = EmbedCalibrationOffsetX,
            OffsetY = EmbedCalibrationOffsetY,
            ScalePercent = EmbedCalibrationScalePercent
        });
        if (!TrySaveSettings("保存本游戏校准")) return;
        Ui.Info($"已把当前校准存给「{SelectedGame.DisplayTitle}」：\n" +
                $"偏移 {EmbedCalibrationOffsetX},{EmbedCalibrationOffsetY}  缩放 {EmbedCalibrationScalePercent}%\n\n" +
                "只对这个游戏生效；其它游戏仍用全局默认。");
        StatusText = "已保存本游戏校准";
    }, () => SelectedGame is not null);
    private RelayCommand? _saveCalib;

    /// <summary>清除当前选中游戏的专用校准（回落全局默认）。</summary>
    public RelayCommand ClearCalibrationForGameCommand => _clearCalib ??= new RelayCommand(() =>
    {
        if (SelectedGame is null) return;
        Settings.SetEmbedCalibration(SelectedGame.Id, null);
        if (!TrySaveSettings("清除本游戏校准")) return;
        Ui.Info($"已清除「{SelectedGame.DisplayTitle}」的专用校准，改回全局默认。");
    }, () => SelectedGame is not null);
    private RelayCommand? _clearCalib;


    /// <summary>
    /// 按游戏原生比例启动（推荐）。勾上 = auto（MV/MZ 读 package.json、Unity 读注册表、兜底 16:9）；
    /// 取消 = 跟随面板（面板接近方形时游戏会被压扁）。
    /// </summary>
    public bool EmbedUseDesignAspect
    {
        get => !string.Equals(Settings.EmbedDesignAspect, "panel", StringComparison.OrdinalIgnoreCase);
        set
        {
            Settings.EmbedDesignAspect = value ? "auto" : "panel";
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }

    /// <summary>鼠标进面板时是否藏系统箭头（默认藏）。</summary>
    public bool EmbedHideSystemCursor
    {
        get => Settings.EmbedHideSystemCursor;
        set { Settings.EmbedHideSystemCursor = value; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    /// <summary>嵌入成功后自动做一次尺寸重排（默认开）。</summary>
    public bool EmbedAutoRelayout
    {
        get => Settings.EmbedAutoRelayout;
        set { Settings.EmbedAutoRelayout = value; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    // ── P0-5：悬浮按钮 / 悬浮面板快捷键设置 ──
    public string[] HostOverlayHotkeyOptions { get; } = { "Alt+G", "Ctrl+Shift+G", "F9", "Ctrl+F9", "无" };

    public string HostOverlayHotkey
    {
        get => string.IsNullOrWhiteSpace(Settings.HostOverlayHotkey) ? "无" : Settings.HostOverlayHotkey;
        set
        {
            Settings.HostOverlayHotkey = string.Equals(value, "无", StringComparison.Ordinal) ? "" : (value ?? "");
            OnPropertyChanged();
            OnPropertyChanged(nameof(HostOverlayHotkeyMessage));
            SaveSettingsDebounced();
        }
    }

    public string HostOverlayHotkeyMessage
    {
        get
        {
            var hk = HostOverlayHotkey;
            if (Settings.HostOverlayHideButtonKeepHotkey && hk == "无")
                return "该组合无效：按钮被隐藏且没有快捷键，运行时已自动保持按钮可见；请设置快捷键或取消隐藏按钮。";
            if (hk == "无") return "不注册全局快捷键（仍可点击悬浮按钮开合）。";
            if (string.Equals(hk, Settings.CheatHotkey, StringComparison.OrdinalIgnoreCase))
                return $"{hk} 已被游戏内作弊热键占用，请换一个（不能保存冲突绑定）。";
            return $"正常：按 {hk} 开合悬浮面板；与游戏内作弊热键 {Settings.CheatHotkey} 分开。";
        }
    }

    public double HostOverlayOpacityPercent
    {
        get => Math.Round(Settings.HostOverlayButtonOpacity * 100);
        set
        {
            var p = Math.Clamp(value, 20, 100);
            if (Math.Abs(Settings.HostOverlayButtonOpacity - p / 100.0) < 0.0001) return;
            Settings.HostOverlayButtonOpacity = p / 100.0;
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }

    public bool HostOverlayAutoFade
    {
        get => Settings.HostOverlayAutoFade;
        set { Settings.HostOverlayAutoFade = value; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    public bool HostOverlaySnapEdge
    {
        get => Settings.HostOverlaySnapEdge;
        set { Settings.HostOverlaySnapEdge = value; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    public bool HostOverlayHideButtonKeepHotkey
    {
        get => Settings.HostOverlayHideButtonKeepHotkey;
        set
        {
            Settings.HostOverlayHideButtonKeepHotkey = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HostOverlayHotkeyMessage));
            SaveSettingsDebounced();
        }
    }

    public string[] HostOverlayButtonSizeOptions { get; } = { "小", "中", "大" };

    public string HostOverlayButtonSizeLabel
    {
        get => (Settings.HostOverlayButtonSize ?? "medium").ToLowerInvariant() switch
        {
            "small" => "小",
            "large" => "大",
            _ => "中"
        };
        set
        {
            Settings.HostOverlayButtonSize = value switch { "小" => "small", "大" => "large", _ => "medium" };
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }

    public RelayCommand ResetHostOverlayPositionsCommand => _resetOverlayPos ??= new RelayCommand(() =>
    {
        var oldPositions = Settings.HostOverlayButtonPositions is null
            ? new Dictionary<string, string>()
            : new Dictionary<string, string>(Settings.HostOverlayButtonPositions);
        Settings.HostOverlayButtonPositions?.Clear();
        if (!TrySaveSettings("重置悬浮按钮位置"))
        {
            Settings.HostOverlayButtonPositions = oldPositions;
            return;
        }
        Ui.Info("已重置全部游戏的悬浮按钮位置。\n下次打开宿主时回到游戏区右下角。");
        StatusText = "已重置悬浮按钮位置";
    });
    private RelayCommand? _resetOverlayPos;

    /// <summary>嵌入后是否等比缩放（true=等比+黑边，false=拉伸铺满）。</summary>
    public bool EmbedKeepAspect
    {
        get => !string.Equals(Settings.EmbedAspect, "stretch", StringComparison.OrdinalIgnoreCase);
        set { Settings.EmbedAspect = value ? "fit" : "stretch"; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    /// <summary>TMP 字体 bundle 路径（TextMeshPro 游戏用）。</summary>
    public string UnityTmpFontPath
    {
        get => Settings.UnityTmpFontPath;
        set { Settings.UnityTmpFontPath = value ?? ""; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    /// <summary>Unity 中文字体（TTF/OTF）。装 XUnity 时复制进游戏并写 OverrideFont。</summary>
    public string UnityCjkFontPath
    {
        get => Settings.UnityCjkFontPath;
        set { Settings.UnityCjkFontPath = value ?? ""; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    public int Concurrency
    {
        get => Settings.Concurrency;
        set { Settings.Concurrency = Math.Clamp(value, 1, 16); OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    public bool ProtectControlCodes
    {
        get => Settings.ProtectControlCodes;
        set
        {
            if (Settings.ProtectControlCodes == value) return;
            Settings.ProtectControlCodes = value;
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }

    public bool UseGlossary
    {
        get => Settings.UseGlossary;
        set { Settings.UseGlossary = value; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    public string[] ContextScopeOptions { get; } = { "关闭", "同一事件", "整张地图", "整包（每份文件一次）" };

    public int ContextScopeIndex
    {
        get => Settings.ContextScope switch { "off" => 0, "map" => 2, "file" => 3, _ => 1 };
        set
        {
            Settings.ContextScope = value switch { 0 => "off", 2 => "map", 3 => "file", _ => "event" };
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }

    public bool GlossaryImportAddOnly
    {
        get => Settings.GlossaryImportAddOnly;
        set { Settings.GlossaryImportAddOnly = value; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    public string[] GlossaryImportScopeOptions { get; } = { "全部", "只全局", "只本游戏" };

    public int GlossaryImportScopeIndex
    {
        get => Settings.GlossaryImportScope switch { "global" => 1, "game" => 2, _ => 0 };
        set
        {
            Settings.GlossaryImportScope = value switch { 1 => "global", 2 => "game", _ => "all" };
            OnPropertyChanged();
            SaveSettingsDebounced();
        }
    }

    public bool AutoScanGlossary
    {
        get => Settings.AutoScanGlossary;
        set { Settings.AutoScanGlossary = value; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    public bool AutoApplyAfterQueue
    {
        get => Settings.AutoApplyAfterQueue;
        set { Settings.AutoApplyAfterQueue = value; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    public bool CacheEnabled
    {
        get => Settings.CacheEnabled;
        set { Settings.CacheEnabled = value; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    /// <summary>每个游戏最多保留几份回写备份（0 = 不自动清理）。</summary>
    public int BackupKeep
    {
        get => Settings.BackupKeepCount;
        set { Settings.BackupKeepCount = Math.Max(0, value); OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    public bool AutoBackup
    {
        get => Settings.AutoBackupBeforePatch;
        set { Settings.AutoBackupBeforePatch = value; OnPropertyChanged(); SaveSettingsDebounced(); }
    }

    public string CacheStats => $"缓存 {Cache.Count} 条译文";

    /// <summary>P0-2：启动读取时 Settings/Library 的禁写或损坏留档状态（空串=正常）。供主界面提示，不改变任何视觉布局。</summary>
    public string StorageWarning { get; private set; } = "";
    public bool HasStorageWarning => StorageWarning.Length > 0;

    private void RefreshStorageWarning()
    {
        var lines = new List<string>();
        if (SettingsStore.IsWriteBlocked(Settings))
            lines.Add("设置文件暂时无法读取或损坏留档失败，本次不会覆盖原文件，请稍后重试。（" +
                      (SettingsStore.LastLoadError ?? "尚未成功读取") + "）");
        if (Library.IsWriteBlocked)
            lines.Add("游戏库文件暂时无法读取或损坏留档失败，本次不会覆盖原文件，请稍后重试。（" +
                      (Library.LastLoadError ?? "尚未成功读取") + "）");
        else if (!string.IsNullOrEmpty(Library.LastCorruptArchivePath))
            lines.Add("游戏库文件曾损坏，原文件已留档到：" + Library.LastCorruptArchivePath);
        var text = string.Join("\n", lines);
        if (string.Equals(text, StorageWarning, StringComparison.Ordinal)) return;
        StorageWarning = text;
        OnPropertyChanged(nameof(StorageWarning));
        OnPropertyChanged(nameof(HasStorageWarning));
    }

    private void ReportStorageError(string action, Exception ex, bool showDialog = true)
    {
        var msg = action + "失败：" + ex.Message;
        Log.Error(msg);
        StatusText = action + "失败，原数据未被覆盖";
        if (showDialog)
        {
            try { Ui.Error(msg); } catch (Exception uiEx) { Log.Error("显示存储错误提示失败：" + uiEx.Message); }
        }
        RefreshStorageWarning();
    }

    /// <summary>P0-2：受控保存设置；StorageWriteException 转成可见错误，返回 false 时调用方不得进入成功状态。</summary>
    private bool TrySaveSettings(string action, bool showDialog = true)
    {
        try
        {
            SettingsStore.Save(Settings);
            RefreshStorageWarning();
            return true;
        }
        catch (StorageWriteException ex)
        {
            ReportStorageError(action, ex, showDialog);
            return false;
        }
    }

    /// <summary>P0-2：受控保存游戏库；StorageWriteException 转成可见错误，返回 false 时调用方不得进入成功状态。</summary>
    private bool TrySaveLibrary(string action, bool showDialog = true)
    {
        try
        {
            Library.Save();
            RefreshStorageWarning();
            return true;
        }
        catch (StorageWriteException ex)
        {
            ReportStorageError(action, ex, showDialog);
            return false;
        }
    }

    public void SaveSettings()
    {
        TrySaveSettings("保存设置");
        Glossary.Save();
        Cache.Save(true);
    }

    private DispatcherTimer? _settingsSaveTimer;
    private void SaveSettingsDebounced()
    {
        var app = System.Windows.Application.Current;
        if (app is null) { TrySaveSettings("保存设置", showDialog: false); return; }
        if (_settingsSaveTimer is null)
        {
            _settingsSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
            _settingsSaveTimer.Tick += (_, _) =>
            {
                _settingsSaveTimer!.Stop();
                // 防抖后台保存：失败写日志/状态栏，不打断用户连续输入；下一次改动会再次尝试。
                TrySaveSettings("保存设置", showDialog: false);
            };
        }
        _settingsSaveTimer.Stop();
        _settingsSaveTimer.Start();
    }

    // ───────────── 游戏库操作 ─────────────

    private async Task AddGameAsync()
    {
        var file = Ui.PickFile("游戏主程序|*.exe|所有文件|*.*", "选择游戏主程序（如 Game.exe）");
        if (string.IsNullOrWhiteSpace(file)) return;
        await AddGameByPathAsync(file);
    }

    public async Task AddGameByPathAsync(string path)
    {
        if (Directory.Exists(path))
        {
            var exes = EngineDetector.FindCandidateExes(path);
            if (exes.Count == 0) { Ui.Info("这个目录里没有找到 .exe 主程序，已改为扫描子目录。"); await AddFolderByPathAsync(path); return; }
            path = exes[0];
        }
        if (!File.Exists(path)) return;

        await Task.Run(async () =>
        {
            await _coverMutationGate.WaitAsync().ConfigureAwait(false);
            string? generatedCover = null;
            var keepGeneratedCover = false;
            try
            {
                var det = EngineDetector.Detect(path);
                var entry = new GameEntry
                {
                    Id = LibraryStore.ComputeId(path),
                    ExePath = det.ExePath,
                    RootDir = det.RootDir,
                    EngineId = det.EngineId,
                    EngineName = det.EngineName,
                    Title = det.Title,
                    AddedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
                };
                try
                {
                    // 自动封面在后台线程生成（此处已是 Task.Run），且先于入库：新条目一次保存就带“素材封面”。
                    // 已存在的记录只要 CoverPath 非空就完全跳过，避免重新生成覆盖/删除用户已有封面。
                    // 生成失败或无可用素材/图标时安静保持无封面，绝不挡住入库。
                    var existing = Library.Get(entry.Id) ?? Library.FindByRoot(entry.RootDir);
                    var needsCover = existing is null || string.IsNullOrWhiteSpace(existing.CoverPath);
                    if (needsCover && !Library.IsWriteBlocked)
                    {
                        var cover = TryGenerateAutoCover(entry);
                        if (cover is not null)
                        {
                            generatedCover = cover.Value.path;
                            entry.CoverPath = generatedCover;
                        }
                    }

                    GameEntry added;
                    try
                    {
                        added = Library.AddOrUpdate(entry);
                        keepGeneratedCover = true;
                    }
                    catch (StorageWriteException ex)
                    {
                        // Core 已回滚本次内存新增/修改；在 UI 线程显示可读错误，不进入“已添加”成功状态。
                        await RunOnUiAsync(() => ReportStorageError("添加游戏并保存游戏库", ex)).ConfigureAwait(false);
                        return;
                    }
                    await RunOnUiAsync(() =>
                    {
                        if (!Games.Any(g => g.Id == added.Id)) Games.Add(added);
                        RebuildFilteredGames();
                        SelectedGame = added;
                        PageIndex = 0;
                        OnPropertyChanged(nameof(GameCountText));
                        StatusText = $"已添加《{added.Title}》· 识别为 {added.EngineName}（{det.Reason}）";
                        RefreshCoverPresentation(added);
                    }).ConfigureAwait(false);
                }
                finally
                {
                    // 只有入库未成功、且内存/记录中没有任何条目引用这张新图时才删除本次生成的文件。
                    if (!keepGeneratedCover && generatedCover is not null &&
                        !Library.Games.Any(g => string.Equals(g.CoverPath, generatedCover, StringComparison.OrdinalIgnoreCase)))
                        CoverService.DeleteCoverFile(generatedCover);
                }
            }
            finally
            {
                _coverMutationGate.Release();
            }
        });
    }

    private async Task AddFolderAsync()
    {
        if (IsScanInProgress) return;
        var dir = Ui.PickFolder("选择游戏根目录（包含 Game.exe 的目录）");
        if (string.IsNullOrWhiteSpace(dir)) return;
        await AddFolderByPathAsync(dir);
    }

    public async Task AddFolderByPathAsync(string dir)
    {
        if (!Directory.Exists(dir)) return;
        if (IsScanInProgress) return; // 扫描期间忽略重复触发，禁止并发扫描同一/另一目录
        using var scanBusy = AcquireBusy("扫描目录");
        var cts = new CancellationTokenSource();
        var generation = Interlocked.Increment(ref _scanGeneration);
        _scanCts = cts;
        BusyText = "正在扫描目录…";
        ScanProgressPercent = 0;
        ScanProgressText = "正在扫描目录…";
        IsScanInProgress = true;
        var canceled = false;
        var completed = false;
        var completionText = "";
        try
        {
            // 捕获当前（UI）同步上下文：回调 Post 回 UI 线程更新属性；扫描本身在后台线程。
            var progress = new ScanProgressSink(SynchronizationContext.Current, p =>
            {
                if (generation != Interlocked.Read(ref _scanGeneration) || !IsScanInProgress) return;
                ApplyScanProgress(p);
            });
            var found = await Task.Run(() => EngineDetector.ScanFolder(dir, int.MaxValue, progress, cts.Token), cts.Token);
            // 取消只在扫描阶段生效：一旦开始合并就完整合并，避免留下半截结果；这里先拒绝“扫描已结束但请求过取消”的情况。
            cts.Token.ThrowIfCancellationRequested();
            if (found.Count == 0)
            {
                completionText = "扫描完成，未发现可识别的游戏";
                StatusText = completionText;
                Ui.Info("没有在这个目录里识别到支持的游戏。可以试试直接拖入 Game.exe。");
            }
            else
            {
                var count = 0;
                var skipped = 0;
                var processed = 0;
                // 只为合并前没有封面记录的条目排后台补图；已有封面（含用户手动设置的）一律不排、不覆盖。
                var pendingCoverIds = new List<string>();
                try
                {
                    foreach (var det in found)
                    {
                        processed++;
                        // 防御：单个结果缺少主程序路径时只跳过它并记日志，不让 ComputeId("") 抛异常拖垮整批合并。
                        if (string.IsNullOrWhiteSpace(det.ExePath))
                        {
                            skipped++;
                            Log.Warn($"扫描结果缺少 ExePath，已跳过：{det.EngineId} / {det.RootDir}");
                            if (processed % 20 == 0) await Task.Yield();
                            continue;
                        }
                        var entry = new GameEntry
                        {
                            Id = LibraryStore.ComputeId(det.ExePath),
                            ExePath = det.ExePath,
                            RootDir = det.RootDir,
                            EngineId = det.EngineId,
                            EngineName = det.EngineName,
                            Title = det.Title,
                            AddedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
                        };
                        var existing = Library.Get(entry.Id) ?? Library.FindByRoot(entry.RootDir);
                        var needsCover = existing is null || string.IsNullOrWhiteSpace(existing.CoverPath);
                        var added = Library.AddOrUpdate(entry, save: false);
                        if (needsCover) pendingCoverIds.Add(added.Id);
                        if (!Games.Any(g => g.Id == added.Id)) Games.Add(added);
                        count++;
                        // 分批让出 UI：大量结果时 Library/Games 的集合通知不会连续霸占调度队列。
                        if (processed % 20 == 0) await Task.Yield();
                    }
                    if (skipped > 0) Log.Warn($"扫描合并共跳过 {skipped} 条缺少 ExePath 的无效结果");
                    if (count > 0)
                    {
                        try
                        {
                            Library.Save();
                            RefreshStorageWarning();
                            // 合并与保存全部成功后，才在后台且不等待地补封面；不改变扫描完成/取消语义。
                            // 若保存失败会在下面 return，不会启动补图，也不会出现“库里没有却生成封面”的情况。
                            if (pendingCoverIds.Count > 0) StartAutoCoverBackfill(pendingCoverIds);
                        }
                        catch (StorageWriteException ex)
                        {
                            // 保存失败：重新读取磁盘已成功落盘的库，丢弃本次尚未保存的扫描合并结果，避免界面显示半状态。
                            Refresh();
                            ScanProgressPercent = 0;
                            ScanProgressText = "扫描结果未保存";
                            ReportStorageError("保存扫描到的游戏", ex);
                            completionText = StatusText;
                            return;
                        }
                    }
                }
                catch (StorageWriteException ex)
                {
                    // 例如读取失败后 Library 处于禁写：Core 已在 AddOrUpdate 前拒绝，没有新增任何游戏。
                    Refresh();
                    ScanProgressPercent = 0;
                    ScanProgressText = "扫描结果未保存";
                    ReportStorageError("保存扫描到的游戏", ex);
                    completionText = StatusText;
                    return;
                }
                RebuildFilteredGames();
                OnPropertyChanged(nameof(GameCountText));
                var suffix = skipped > 0 ? $"，跳过 {skipped} 条无效结果" : "";
                StatusText = $"扫描完成，新增/更新 {count} 个游戏{suffix}";
                completionText = StatusText;
            }
            completed = true;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // 用户取消：不弹错误、不添加任何结果，由 finally 复位状态并写入“已取消扫描”。
            canceled = true;
        }
        catch (Exception)
        {
            if (generation == Interlocked.Read(ref _scanGeneration))
            {
                ScanProgressPercent = 0;
                ScanProgressText = "扫描失败";
            }
            throw; // 其它异常仍交给 AsyncRelayCommand 记录/提示；finally 保证扫描状态复位
        }
        finally
        {
            if (generation == Interlocked.Read(ref _scanGeneration))
            {
                _scanCts = null;
                IsScanInProgress = false;
                if (canceled)
                {
                    ScanProgressPercent = 0;
                    ScanProgressText = "已取消扫描";
                    StatusText = "已取消扫描";
                }
                else if (completed)
                {
                    // 不依赖异步排队的最后一条进度回调：这里直接把最终状态落定。
                    ScanProgressPercent = 100;
                    ScanProgressText = completionText;
                }
            }
            cts.Dispose();
        }
    }

    public void Refresh()
    {
        Library.Load();
        RefreshStorageWarning();
        Games.Clear();
        foreach (var g in OrderLibraryGames(Library.Games, LibrarySortMode)) Games.Add(g);
        RebuildFilteredGames();
        OnPropertyChanged(nameof(GameCountText));
        OnPropertyChanged(nameof(FavoriteCount));
        OnPropertyChanged(nameof(HiddenCount));
        StatusText = Library.IsWriteBlocked
            ? "游戏库读取失败，已禁止写入并保留原文件；请稍后重试"
            : $"已刷新，共 {Games.Count} 个游戏";
        // 手动刷新/目录变化后同样补缺：已失败或用户清除过的条目由轻量记忆跳过，不会每次刷新重复读素材。
        ScheduleStartupCoverBackfill();
    }

    /// <summary>当前库内已收藏数量（只读统计，不改变“全部游戏”的计数口径）。</summary>
    public int FavoriteCount => Games.Count(g => g.Favorite);
    /// <summary>当前库内已隐藏数量（Games 是完整库集合；隐藏仅影响 FilteredGames 的默认可见性）。</summary>
    public int HiddenCount => Games.Count(g => g.Hidden);

    // ───────────── 游戏库收藏筛选 / 排序方式（持久化到 AppSettings） ─────────────

    /// <summary>排序方式 0：收藏优先 → 最近启动降序 → 标题升序（默认，保持原有收藏排序）。</summary>
    public const int LibrarySortFavoriteFirst = 0;
    /// <summary>排序方式 1：最近启动降序 → 标题升序（不看收藏）。</summary>
    public const int LibrarySortRecentlyLaunched = 1;
    /// <summary>排序方式 2：名称 A→Z（同标题按最近启动降序）。</summary>
    public const int LibrarySortTitleAsc = 2;
    /// <summary>排序方式 3：名称 Z→A（同标题按最近启动降序）。</summary>
    public const int LibrarySortTitleDesc = 3;

    /// <summary>排序下拉选项；下标与 <see cref="LibrarySortMode"/> 一一对应（Length = 4）。</summary>
    public IReadOnlyList<string> LibrarySortOptions { get; } = new[] { "收藏优先", "最近启动", "名称 A→Z", "名称 Z→A" };

    /// <summary>非法/越界的排序值回落到默认 0，保证 ComboBox 下标与设置始终合法。</summary>
    public static int NormalizeLibrarySortMode(int mode) =>
        mode is >= LibrarySortFavoriteFirst and <= LibrarySortTitleDesc ? mode : LibrarySortFavoriteFirst;

    /// <summary>
    /// 排序方式（0..3）。切换时同步走 TrySaveSettings 持久化到 settings.json；失败则回滚旧值并提示失败（不假成功）。
    /// </summary>
    public int LibrarySortMode
    {
        get => NormalizeLibrarySortMode(Settings.LibrarySortMode);
        set
        {
            var next = NormalizeLibrarySortMode(value);
            var old = NormalizeLibrarySortMode(Settings.LibrarySortMode);
            if (old == next)
            {
                if (value != next) OnPropertyChanged(); // 非法输入归一化后让控件回到合法下标
                return;
            }
            Settings.LibrarySortMode = next;
            if (!TrySaveSettings("保存排序方式", showDialog: false))
            {
                Settings.LibrarySortMode = old;
                OnPropertyChanged();
                StatusText = "排序方式未保存，已恢复为原来的排序（原设置未被覆盖）";
                return;
            }
            OnPropertyChanged();
            OnPropertyChanged(nameof(LibrarySortDescription));
            RebuildFilteredGames();
            StatusText = LibrarySortDescription;
        }
    }

    /// <summary>当前排序方式的中文说明（库页排序说明文本绑定它）。</summary>
    public string LibrarySortDescription => LibrarySortMode switch
    {
        LibrarySortRecentlyLaunched => "排序：最近启动 ↓",
        LibrarySortTitleAsc => "排序：名称 A→Z",
        LibrarySortTitleDesc => "排序：名称 Z→A",
        _ => "排序：收藏优先 · 最近启动 ↓"
    };

    /// <summary>
    /// “仅显示收藏”筛选（覆盖所有排序方式）。切换时同步保存到 settings.json，失败回滚旧值并提示不假成功；
    /// 成功后立刻重新过滤 FilteredGames（与搜索/卡片状态/标签筛选兼容：后两者由 Shell 按此顺序继续过滤）。
    /// </summary>
    public bool LibraryFavoriteOnly
    {
        get => Settings.LibraryFavoriteOnly;
        set
        {
            if (Settings.LibraryFavoriteOnly == value) return;
            Settings.LibraryFavoriteOnly = value;
            if (!TrySaveSettings("保存收藏筛选", showDialog: false))
            {
                Settings.LibraryFavoriteOnly = !value;
                OnPropertyChanged();
                StatusText = "「仅显示收藏」未保存，已恢复为原来的显示范围（原设置未被覆盖）";
                return;
            }
            OnPropertyChanged();
            RebuildFilteredGames();
            StatusText = value ? "已开启「仅显示收藏」" : "已关闭「仅显示收藏」，显示全部游戏";
        }
    }

    /// <summary>
    /// “显示已隐藏”开关（默认 false 时 FilteredGames 排除 Hidden=true 的游戏；开启后隐藏项按原排序位置显示）。
    /// 与收藏筛选一致：同步保存 settings.json，失败回滚旧值并提示未保存（不调用 Ui.Error 弹框）。
    /// </summary>
    public bool LibraryShowHidden
    {
        get => Settings.LibraryShowHidden;
        set
        {
            if (Settings.LibraryShowHidden == value) return;
            Settings.LibraryShowHidden = value;
            if (!TrySaveSettings("保存显示已隐藏", showDialog: false))
            {
                Settings.LibraryShowHidden = !value;
                OnPropertyChanged();
                StatusText = "「显示已隐藏」未保存，已恢复为原来的显示范围（原设置未被覆盖）";
                return;
            }
            OnPropertyChanged();
            RebuildFilteredGames();
            StatusText = value ? "已开启「显示已隐藏」，已隐藏的游戏按原排序位置显示" : "已关闭「显示已隐藏」，隐藏的游戏不再显示";
        }
    }

    /// <summary>库页空态说明：全部游戏都被隐藏时引导开启「显示已隐藏」；否则延续仅收藏/通用说明。</summary>
    public string LibraryEmptyHint
    {
        get
        {
            if (!LibraryShowHidden && Games.Count > 0 && Games.All(g => g.Hidden))
                return $"当前有 {HiddenCount} 个已隐藏的游戏，开启「显示已隐藏」可查看。";
            return LibraryFavoriteOnly
                ? (Games.Any(g => g.Favorite)
                    ? "当前搜索或筛选条件下没有收藏的游戏，可清除条件后查看全部。"
                    : "还没有收藏的游戏：点击卡片上的「☆ 收藏」加入收藏，之后可在这里只看收藏。")
                : "当前搜索或筛选条件下没有游戏，可清除条件后查看全部。";
        }
    }

    /// <summary>
    /// 统一排序：0=收藏优先→最近启动↓→标题↑；1=最近启动↓→标题↑；2=名称 A→Z；3=名称 Z→A。
    /// 标题沿用既有默认字符串比较（与旧 ThenBy(x => x.Title) 一致），同标题时以最近启动降序稳定次序。
    /// </summary>
    private static IEnumerable<GameEntry> OrderLibraryGames(IEnumerable<GameEntry> source, int sortMode) =>
        NormalizeLibrarySortMode(sortMode) switch
        {
            LibrarySortRecentlyLaunched => source.OrderByDescending(g => g.LastLaunchAt).ThenBy(g => g.Title),
            LibrarySortTitleAsc => source.OrderBy(g => g.Title).ThenByDescending(g => g.LastLaunchAt),
            LibrarySortTitleDesc => source.OrderByDescending(g => g.Title).ThenByDescending(g => g.LastLaunchAt),
            _ => source.OrderByDescending(g => g.Favorite).ThenByDescending(g => g.LastLaunchAt).ThenBy(g => g.Title)
        };

    /// <summary>
    /// 收藏 / 取消收藏：走 Library.Save 的受控保存（三方合并、跨进程锁）。
    /// 保存失败（StorageWriteException）时回滚 Favorite、Ui.Error/日志/状态栏均提示失败，不改变排序；成功后按收藏优先重建可见顺序。
    /// </summary>
    public bool ToggleFavorite(GameEntry? game)
    {
        if (game is null) return false;
        var live = Library.Games.FirstOrDefault(g => string.Equals(g.Id, game.Id, StringComparison.OrdinalIgnoreCase));
        if (live is null) return false;
        var oldValue = live.Favorite;
        live.Favorite = !oldValue;
        if (!TrySaveLibrary("保存收藏状态"))
        {
            // 原磁盘文件未被覆盖；恢复本次点击前的 Favorite，不把未落盘的改变留在 UI/内存里。
            live.Favorite = oldValue;
            OnPropertyChanged(nameof(FavoriteCount));
            StatusText = oldValue
                ? "取消收藏未保存，已恢复为已收藏状态（原游戏库未被覆盖）"
                : "收藏未保存，收藏状态未改变（原游戏库未被覆盖）";
            return false;
        }
        StatusText = live.Favorite
            ? $"已收藏《{live.DisplayTitle}》，已优先排在游戏库最前"
            : $"已取消收藏《{live.DisplayTitle}》";
        RebuildFilteredGames();
        OnPropertyChanged(nameof(FavoriteCount));
        return true;
    }

    /// <summary>
    /// 隐藏 / 取消隐藏：只改 GameEntry.Hidden 并走 Library.Save 持久化，不删除库条目、游戏文件或翻译项目。
    /// 保存失败（StorageWriteException）回滚 Hidden 并 Ui.Error/日志/状态栏提示，不改变顺序；
    /// 成功后重建 FilteredGames 并按 LibraryShowHidden 决定是否从当前列表隐藏（Games/Library 仍保留该对象）。
    /// </summary>
    public bool ToggleHidden(GameEntry? game)
    {
        if (game is null) return false;
        var live = Library.Games.FirstOrDefault(g => string.Equals(g.Id, game.Id, StringComparison.OrdinalIgnoreCase));
        if (live is null) return false;
        var oldValue = live.Hidden;
        live.Hidden = !oldValue;
        if (!TrySaveLibrary("保存隐藏状态"))
        {
            live.Hidden = oldValue;
            OnPropertyChanged(nameof(HiddenCount));
            StatusText = oldValue
                ? "取消隐藏未保存，已恢复为已隐藏状态（原游戏库未被覆盖）"
                : "隐藏未保存，隐藏状态未改变（原游戏库未被覆盖）";
            return false;
        }
        StatusText = live.Hidden
            ? $"已隐藏《{live.DisplayTitle}》，可在「显示已隐藏」中查看"
            : $"已取消隐藏《{live.DisplayTitle}》";
        RebuildFilteredGames();
        OnPropertyChanged(nameof(HiddenCount));
        return true;
    }

    private async Task RemoveGameAsync()
    {
        if (SelectedGame is null) return;
        if (!Ui.Confirm($"从库中移除《{SelectedGame.Title}》？\n（只移除记录，不删除游戏文件，翻译记录会保留）")) return;
        var removing = SelectedGame;
        if (!Library.TryRemove(removing.Id, out var removeError))
        {
            // Core 已恢复内存被删条目；界面集合保持原样，不进入“已移除”状态。
            ReportStorageError("从游戏库移除", new StorageWriteException(removeError));
            return;
        }
        Games.Remove(removing);
        SelectedGame = null;
        RebuildFilteredGames();
        OnPropertyChanged(nameof(GameCountText));
        OnPropertyChanged(nameof(FavoriteCount));
        OnPropertyChanged(nameof(HiddenCount));
        await Task.CompletedTask;
    }

    private async void LaunchGame()
    {
        if (SelectedGame is null) return;
        if (SelectedGame.RunInJapanese)
        {
            var launching = SelectedGame;
            StatusText = $"正在以日区启动《{launching.Title}》…";
            try
            {
                var (ok, localeMessage) = await TryLaunchGameInJapaneseAsync(launching);
                if (!ok)
                {
                    StatusText = "以日区启动失败";
                    Ui.Error(localeMessage);
                    return;
                }
                StatusText = localeMessage;
            }
            catch (Exception ex)
            {
                StatusText = "以日区启动失败";
                Ui.Error("以日区启动失败：" + ex.Message);
            }
            return;
        }
        try
        {
            if (!File.Exists(SelectedGame.ExePath)) { Ui.Error("找不到游戏主程序：" + SelectedGame.ExePath); return; }
            var psi = new ProcessStartInfo(SelectedGame.ExePath)
            {
                WorkingDirectory = SelectedGame.RootDir,
                UseShellExecute = true
            };
            if (SelectedGame.EngineId == "electron")
            {
                // 从宿主继承来的 ELECTRON_RUN_AS_NODE=1 会让 Electron 游戏以 Node 模式启动后直接退出；
                // UseShellExecute=true 时改不了环境变量，所以这类游戏走直接启动
                psi.UseShellExecute = false;
                psi.Environment.Remove("ELECTRON_RUN_AS_NODE");
            }
            Process.Start(psi);
            var launchGame = SelectedGame;
            var oldLastLaunchAt = launchGame.LastLaunchAt;
            launchGame.LastLaunchAt = DateTimeOffset.Now.ToUnixTimeMilliseconds();
            if (!TrySaveLibrary("保存启动记录"))
            {
                // 进程已经启动成功，不能误报“启动失败”；仅回滚未落盘的启动时间并说明记录未保存。
                launchGame.LastLaunchAt = oldLastLaunchAt;
                OnPropertyChanged(nameof(SelectedGame));
                StatusText = $"游戏《{launchGame.Title}》已启动，但启动记录未保存（原游戏库未被覆盖）";
                return;
            }
            OnPropertyChanged(nameof(SelectedGame));
            StatusText = "已启动《" + launchGame.Title + "》";
        }
        catch (Exception ex)
        {
            Ui.Error("启动失败：" + ex.Message);
        }
    }

    private void RebuildFilteredGames()
    {
        FilteredGames.Clear();
        var q = Games.AsEnumerable();
        if (!LibraryShowHidden) q = q.Where(g => !g.Hidden);
        if (LibraryFavoriteOnly) q = q.Where(g => g.Favorite);
        if (!string.IsNullOrWhiteSpace(SearchText))
            q = q.Where(g => g.DisplayTitle.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
                             g.Title.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
                             g.EngineName.Contains(SearchText, StringComparison.OrdinalIgnoreCase));
        // 隐藏（默认排除）/仅收藏/搜索只决定命中集合且取交集；排序由当前选中的排序方式决定（隐藏项开启显示后保持原排序位置）。
        foreach (var g in OrderLibraryGames(q, LibrarySortMode))
            FilteredGames.Add(g);
        OnPropertyChanged(nameof(LibraryEmptyHint));
    }

    // ───────────── 提取 ─────────────

    private async Task ExtractAsync()
    {
        var game = SelectedGame;
        if (game is null) return;
        if (_loadProjectsInBackground && IsProjectLoading) await WaitForProjectLoadAsync();
        if (!ReferenceEquals(SelectedGame, game)) return;
        var loadVersionAtStart = _projectLoadVersion;
        var adapter = EngineRegistry.Get(game.EngineId);
        if (!adapter.CanExtract)
        {
            Ui.Info($"{game.EngineName} 暂不支持自动提取。\n当前支持：RPG Maker MV/MZ、Ren'Py、Tyrano、Kirikiri（散装脚本）、WOLF/RGSS（只读）、通用文本。");
            return;
        }

        if (Project != null && Project.Segments.Count > 0)
        {
            if (!Ui.Confirm($"已有 {Project.Segments.Count} 条文本记录（其中 {Project.DoneCount} 条已翻译）。\n重新提取会保留已翻译内容（按原文匹配），继续吗？"))
                return;
        }

        using var extractBusy = AcquireBusy("提取文本");
        BusyText = "正在提取游戏文本…"; ProgressPercent = 0;
        _cts = new CancellationTokenSource();
        try
        {
            var progress = new Progress<string>(msg => BusyText = msg);
            var result = await Task.Run(() => adapter.Extract(game, Settings.Extraction, progress, _cts.Token));

            if (game != SelectedGame) return;
            var project = Project ?? new TranslationProject
            {
                GameId = game.Id,
                GameTitle = game.DisplayTitle,
                EngineId = game.EngineId,
                CreatedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
            };

            // 保留已有译文：按原文匹配
            var previous = project.Segments.GroupBy(s => s.Original).ToDictionary(g => g.Key, g => g.First().Translated);

            // 防呆：如果这次提取到的东西和现有项目几乎不重合，多半是"在译文文件上重新提取"——
            // 项目里的原文会变成中文，之后再导入英文译文就一条都对不上
            if (previous.Count >= 200 && result.Segments.Count > 0)
            {
                var prevSet = new HashSet<string>(previous.Keys, StringComparer.Ordinal);
                var overlap = result.Segments.Count(s => prevSet.Contains(s.Original)) / (double)result.Segments.Count;
                if (overlap < 0.05)
                {
                    var go = Ui.Confirm(
                        $"注意：这次提取到的原文和现有项目几乎没有重合（重合 {overlap:P0}）。\n\n" +
                        "最常见原因：游戏文件已经应用过译文——在它上面重新提取，项目里的原文会变成中文，\n" +
                        "之后再导入英文译文就匹配不上了。\n\n" +
                        "建议：点「取消」→ 到「游戏库」当前游戏的「翻译回写备份」点「还原」（或「从还原包复原…」）恢复原始文件 → 再提取。\n\n" +
                        "仍然继续吗？（继续会覆盖现有项目）");
                    if (!go) { StatusText = "已取消提取（项目没有变化）"; return; }
                }
            }

            // 防呆：源语言不是中日韩，但提取出来的原文大多是中文 → 文件可能已经是译文
            if (!IsCjkLanguage(Settings.SourceLang) && result.Segments.Count >= 50)
            {
                var cjk = result.Segments.Count(s => HasCjk(s.Original));
                if (cjk > result.Segments.Count * 0.5)
                    result.Warnings.Add("提取到的原文大部分是中文——这个文件可能已经应用过译文了；" +
                                        "建议先还原原始文件再提取，否则译文/导入会匹配不上。");
            }

            project.Segments = result.Segments;
            if (previous.Count > 0)
            {
                foreach (var seg in project.Segments)
                    if (previous.TryGetValue(seg.Original, out var t) && !string.IsNullOrWhiteSpace(t))
                        seg.Translated = t;
            }
            project.SourceLang = Settings.SourceLang;
            project.TargetLang = Settings.TargetLang;
            project.ProviderId = Settings.ProviderId;
            var saved = await ProjectSaveQueue.Enqueue(project, "extract");
            if (!saved || !ReferenceEquals(SelectedGame, game) || loadVersionAtStart != _projectLoadVersion
                || (Project is not null && !ReferenceEquals(Project, project)))
                return;
            Project = project;

            ApplyFilter();
            PageIndex = 1;
            ProgressPercent = 100;
            StatusText = result.Summary + (result.Warnings.Count > 0 ? $"（{result.Warnings.Count} 个提示）" : "");
            if (Settings.AutoScanGlossary) await ScanGlossaryAsync(preScan: true);
            if (result.Warnings.Count > 0)
                Ui.Info(result.Summary + "\n\n提示：\n" + string.Join("\n", result.Warnings.Take(12)));
        }
        catch (OperationCanceledException) { StatusText = "已取消提取"; }
        catch (Exception ex)
        {
            Log.Error(ex.ToString());
            Ui.Error("提取失败：" + ex.Message);
        }
        finally
        {
            RefreshStats(); _cts?.Dispose(); _cts = null;
        }
    }

    // ───────────── 翻译 ─────────────

    private bool PrepareTranslation()
    {
        if (Project is null) { Ui.Info("请先点击“提取文本”。"); return false; }
        if (!PrepareProvider()) return false;
        if (Settings.SourceLang == Settings.TargetLang)
        {
            Ui.Info("源语言和目标语言相同，无法翻译。");
            return false;
        }
        return true;
    }

    /// <summary>只检查"引擎/Key"，不要求有翻译项目（术语翻译、测试连接都用得上）。</summary>
    private bool PrepareProvider()
    {
        var provider = TranslationProviders.Create(Settings.ProviderId);
        if (provider.RequiresApiKey && string.IsNullOrWhiteSpace(Settings.GetProvider(Settings.ProviderId).ApiKey))
        {
            Ui.Info($"“{provider.Name}”需要 API Key。\n请到「设置」页填写后再回来翻译。");
            PageIndex = 4;
            return false;
        }
        var usedTokens = Settings.UsagePromptTokensTotal + Settings.UsageCompletionTokensTotal;
        if (IsUsageBudgetReached(usedTokens, Settings.UsageBudgetTokens))
        {
            Ui.Info($"累计 token 已达到预算上限（{usedTokens:N0} / {Settings.UsageBudgetTokens:N0}），已阻止继续翻译。\n请到「设置」页提高预算上限或清零累计后再翻译。");
            PageIndex = 4;
            return false;
        }
        return true;
    }

    private bool IsPending(Segment s, bool retryFailed)
        => !s.Excluded && (!s.HasTranslation || (retryFailed && s.Failed)) && PassLanguageForTranslate(s);

    internal async Task TrialAsync()
    {
        var game = SelectedGame;
        if (game is null || Busy) return;
        if (_loadProjectsInBackground && IsProjectLoading) await WaitForProjectLoadAsync();
        if (!ReferenceEquals(SelectedGame, game)) return;
        PageIndex = 1;
        if (Project is null || Project.Total == 0) await ExtractAsync();
        var project = Project;
        if (SelectedGame != game || project is null || !PrepareTranslation()) return;

        var eligible = project.Segments.Where(s => !s.Excluded && !string.IsNullOrWhiteSpace(s.Original)
            && PassLanguageForTranslate(s));
        var first = eligible.FirstOrDefault(s => s.Kind == "message" && s.ShortFile.StartsWith("Map", StringComparison.OrdinalIgnoreCase))
            ?? eligible.FirstOrDefault(s => s.Kind == "message") ?? eligible.FirstOrDefault();
        if (first is null) { Ui.Info("当前范围没有可试翻的文本。"); return; }
        var eventEnd = first.Locator.IndexOf(".list[", StringComparison.Ordinal);
        var prefix = eventEnd < 0 ? "" : first.Locator[..(eventEnd + 6)];
        var originals = eligible.SkipWhile(s => s != first).Where(s => s.File == first.File
            && s.Locator.StartsWith(prefix, StringComparison.Ordinal)
            && (first.Kind != "message" || s.Kind is "message" or "choice")).Take(5).ToList();
        var sample = new TranslationProject
        {
            GameId = project.GameId, SourceLang = Settings.SourceLang, TargetLang = Settings.TargetLang,
            Segments = originals.Select(s => new Segment { Id = s.Id, Original = s.Original,
                File = s.File, Locator = s.Locator, Kind = s.Kind, Speaker = s.Speaker }).ToList()
        };
        using var trialBusy = AcquireBusy("试翻");
        BusyText = $"正在试翻 {sample.Total} 条文本…";
        _cts = new CancellationTokenSource();
        var trialService = new TranslationService();
        try
        {
            // P1-B：试翻是真实模型请求（preview 只是不读写缓存/不计术语命中），必须与手动/队列一样进 usage 总账。
            var (_, trialUsage) = await RunTranslationWithUsageAccountingAsync(
                () => trialService.RunAsync(sample, Settings, Glossary, Cache, _ => true, null, _cts.Token, preview: true),
                () => RecordRunTranslationUsage(trialService));
            if (_cts.IsCancellationRequested || Project != project) return;
            var pairs = string.Join("\n\n", sample.Segments.Select(s => s.Original + "\n" +
                (s.Failed ? "失败 · " + s.Error : s.Translated)));
            var title = $"试翻一段 · {first.ShortFile} · {sample.DoneCount}/{sample.Total}";
            var titleWithUsage = title + (trialUsage.Length > 0 ? " · " + trialUsage : "");
            if (sample.DoneCount == 0 || originals.All(s => s.HasTranslation))
                Ui.Info(titleWithUsage + "\n\n" + pairs);
            else if (Ui.Confirm(pairs + "\n\n将成功的译文填入项目中的空白项？", title))
            {
                foreach (var (original, trial) in originals.Zip(sample.Segments))
                    if (!original.HasTranslation && trial.HasTranslation && !trial.Failed)
                    {
                        original.Translated = trial.Translated;
                        original.Failed = false;
                        original.Error = "";
                    }
                await ProjectSaveQueue.Enqueue(project, "trial");
                ApplyFilter();
                RefreshStats();
            }
            StatusText = titleWithUsage;
        }
        catch (OperationCanceledException)
        {
            if (trialService.BudgetStopped)
            {
                StatusText = "已达 token 预算上限，已停止试翻";
                Ui.Info($"累计 token 已达到预算上限（预算 {Settings.UsageBudgetTokens:N0}），试翻已停止；已产生的 usage 已记入累计。");
            }
            else StatusText = "已停止试翻";
        }
        finally { _cts.Dispose(); _cts = null; }
    }

    private async Task TranslateAsync()
    {
        _lastTranslationCompleted = false;
        if (!PrepareTranslation()) return;
        await RunTranslationAsync(seg => IsPending(seg, RetryFailed), "全部未翻译");
    }

    private async Task TranslateMapAsync()
    {
        if (!PrepareTranslation() || Project is null) return;
        if (SelectedMap is null) { Ui.Info("没有可选择的地图（缺 MapInfos.json）。"); return; }
        var map = SelectedMap;
        var file = map.FileName;
        var count = Project.Segments.Count(s => IsPending(s, RetryFailed) &&
                                                s.File.EndsWith(file, StringComparison.OrdinalIgnoreCase));
        if (count == 0)
        {
            Ui.Info($"「{map.Display}」里没有待翻译的条目。\n（先点「提取文本」；或这张地图已经翻完了）");
            return;
        }
        await RunTranslationAsync(
            seg => IsPending(seg, RetryFailed) && seg.File.EndsWith(file, StringComparison.OrdinalIgnoreCase),
            $"地图 {map.Id}：{map.Name}");
    }

    private async Task TranslateMapRangeAsync()
    {
        if (!PrepareTranslation() || Project is null) return;
        if (SelectedMap is null) { Ui.Info("没有可选择的地图（缺 MapInfos.json）。"); return; }
        var count = MapBatchOptions[MapBatchCountIndex];
        var ids = MapCatalog.Range(Maps, SelectedMap.Id, count);
        if (ids.Count == 0) { Ui.Info("选中地图之后没有可翻的地图。"); return; }
        var files = ids.Select(MapCatalog.FileNameOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var pending = Project.Segments.Count(s => IsPending(s, RetryFailed) &&
            files.Any(f => s.File.EndsWith(f, StringComparison.OrdinalIgnoreCase)));
        if (pending == 0) { Ui.Info($"这 {ids.Count} 张地图都已翻完。"); return; }
        await RunTranslationAsync(
            seg => IsPending(seg, RetryFailed) && files.Any(f => seg.File.EndsWith(f, StringComparison.OrdinalIgnoreCase)),
            $"地图 {ids[0]}–{ids[^1]}（{ids.Count} 张，共 {pending} 条待翻）");
    }

    /// <summary>拖拽/上下移：把第 from 项移到第 to 项。</summary>
    public void MoveQueueItem(int from, int to)
    {
        if (from < 0 || from >= TranslationQueue.Count) return;
        var list = TranslationQueue.ToList();
        QueueOrder.Move(list, from, to);
        TranslationQueue.Clear();
        foreach (var item in list) TranslationQueue.Add(item);
        SaveQueue();
    }
    private void SaveQueue()
    {
        if (SelectedGame is null) return;
        QueueStore.Save(TranslationQueue.Select(q => new QueueEntry
        {
            GameId = q.GameId, GameName = q.GameName, Label = q.Label, Mode = q.Mode, MapIds = q.MapIds, Enabled = q.Enabled
        }));
        OnPropertyChanged(nameof(QueueSummaryText));
    }

    private void ClearQueue()
    {
        TranslationQueue.Clear();
        QueueStore.Clear();
        OnPropertyChanged(nameof(QueueSummaryText));
        StatusText = "队列已清空";
        RefreshCommands();
    }
    private void EnqueueMaps(IEnumerable<int> ids, string label, string mode = "translate")
    {
        var list = ids.Distinct().OrderBy(i => i).ToList();
        if (list.Count == 0) { Ui.Info("没有可加入的地图。"); return; }
        var gameId = SelectedGame?.Id ?? "";
        if (TranslationQueue.Any(q => q.GameId == gameId && q.Mode == mode && q.MapIds.SequenceEqual(list)))
        {
            StatusText = "队列里已有相同的任务";
            return;
        }
        TranslationQueue.Add(new QueueItem
        {
            GameId = gameId, GameName = SelectedGame?.Title ?? "", Label = label, Mode = mode,
            MapIds = list, Status = "待处理"
        });
        SaveQueue();
        StatusText = $"已加入队列：{label}（{list.Count} 张）";
        RefreshCommands();
    }

    private void EnqueueRange()
    {
        if (SelectedMap is null) return;
        var n = MapBatchOptions[MapBatchCountIndex];
        EnqueueMaps(MapCatalog.Range(Maps, SelectedMap.Id, n), $"地图 {SelectedMap.Id} 起 {n} 张");
    }

    private void EnqueueToEnd()
    {
        if (SelectedMap is null) return;
        EnqueueMaps(MapCatalog.From(Maps, SelectedMap.Id), $"地图 {SelectedMap.Id} 到末尾");
    }

    private async Task TranslateToEndAsync()
    {
        if (!PrepareTranslation() || Project is null || SelectedMap is null) return;
        var ids = MapCatalog.From(Maps, SelectedMap.Id);
        if (ids.Count == 0) { Ui.Info("选中地图之后没有地图。"); return; }
        var files = ids.Select(MapCatalog.FileNameOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
        await RunTranslationAsync(
            seg => IsPending(seg, RetryFailed) && files.Any(f => seg.File.EndsWith(f, StringComparison.OrdinalIgnoreCase)),
            $"地图 {ids[0]} 到末尾（{ids.Count} 张）");
    }

    private void RecordHistory(string gameId, string gameName, string label, string mode, string source,
        string result, int done, int total, long elapsedMs, IEnumerable<int>? mapIds = null)
    {
        var entry = new QueueHistoryEntry
        {
            Time = DateTime.Now.ToString("MM-dd HH:mm:ss"),
            GameId = gameId, GameName = gameName, Label = label, Mode = mode, Source = source,
            Result = result, Done = done, Total = total, ElapsedMs = elapsedMs,
            MapIds = mapIds?.ToList() ?? new List<int>()
        };
        QueueHistory.Insert(0, entry);
        while (QueueHistory.Count > 50) QueueHistory.RemoveAt(QueueHistory.Count - 1);
        QueueHistoryStore.Append(entry);
        RebuildHistoryFilter();
    }

    private void RecordQueueHistory(QueueItem item, string result, System.Diagnostics.Stopwatch sw)
        => RecordHistory(item.GameId, item.GameLabel, item.Label, item.Mode, "queue",
            result, item.Done, item.Total, sw.ElapsedMilliseconds, item.MapIds);

    private void RebuildHistoryFilter()
    {
        var selected = HistoryGameOptions.Count > HistoryFilterIndex && HistoryFilterIndex >= 0
            ? HistoryGameOptions[HistoryFilterIndex] : "全部游戏";
        HistoryGameOptions.Clear();
        HistoryGameOptions.Add("全部游戏");
        foreach (var g in QueueHistory.Select(h => h.GameName).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct())
            HistoryGameOptions.Add(g);
        HistoryFilterIndex = Math.Max(0, HistoryGameOptions.IndexOf(selected));
        ApplyHistoryFilter();
    }

    private void ApplyHistoryFilter()
    {
        var game = HistoryGameOptions.Count > HistoryFilterIndex && HistoryFilterIndex > 0
            ? HistoryGameOptions[HistoryFilterIndex] : null;
        FilteredQueueHistory.Clear();
        foreach (var h in QueueHistory.Where(h => game is null || h.GameName == game))
            FilteredQueueHistory.Add(h);
    }

    public void RerunHistory(QueueHistoryEntry? entry)
    {
        if (entry is null) return;
        var game = Games.FirstOrDefault(g => g.Id == entry.GameId) ??
                   Games.FirstOrDefault(g => g.Title == entry.GameName);
        if (game is null) { Ui.Info("历史里的游戏不在游戏库中，无法重跑。"); return; }
        var item = new QueueItem
        {
            GameId = game.Id, GameName = game.Title, Label = entry.Label + "（重跑）",
            Mode = entry.Mode, MapIds = entry.MapIds.ToList(), Enabled = true, Status = "待处理"
        };
        TranslationQueue.Add(item);
        SaveQueue(); RefreshCommands();
        if (game.Id == SelectedGame?.Id && Project is not null && Ui.Confirm($"已加入队列：{item.Display}\n现在开始执行吗？"))
            _ = StartQueueAsync();
        else
            StatusText = "已加入队列：" + item.Display;
    }
    /// <summary>
    /// Medium2：把本次 RunAsync 已累计的 usage 累加进设置账本。只要本次 run 产生了 usage（total&gt;0）就记一次；
    /// 是否落盘/生成摘要由调用方统一处理。纯设置操作，便于自测直接断言 Settings.Usage*Total。
    /// </summary>
    internal static bool AccumulateRunTranslationUsage(AppSettings settings, TranslationService service)
        => UsageLedger.Accumulate(settings, service);

    /// <summary>Medium2：一次 run 入账后的“本轮 + 累计”摘要；无 usage 时返回空串（与旧 RecordTranslationUsage 文案一致）。</summary>
    internal static string FormatRunTranslationUsageSummary(AppSettings settings, TranslationService service, ProviderSettings ps)
    {
        if (!service.RunHasTokenUsage) return "";
        var one = service.BuildUsageSummary(ps);
        if (string.IsNullOrEmpty(one)) return "";
        var cumulative = settings.UsagePromptTokensTotal + settings.UsageCompletionTokensTotal;
        var summary = one + $" · 累计 {cumulative:N0} tokens（{settings.UsageRequestsTotal} 次带 usage）";
        summary += TranslationService.FormatBudgetWarning(cumulative, settings.UsageBudgetTokens);
        return summary;
    }

    /// <summary>
    /// Medium2：用 try/finally 包住一次 RunAsync，无论成功、ProjectSaveFailedException、取消还是其他异常，
    /// 退出时都只调用一次 recordUsage；成功时返回退出时生成的摘要供 UI 使用，失败时原异常继续向上抛。
    /// </summary>
    internal static async Task<(int Result, string UsageText)> RunTranslationWithUsageAccountingAsync(
        Func<Task<int>> run, Func<string> recordUsage)
    {
        var result = 0;
        var usageText = "";
        try
        {
            result = await run();
        }
        finally
        {
            try { usageText = recordUsage(); }
            catch (Exception ex) { Log.Error("记录翻译 usage 失败（不覆盖原翻译结果/异常）：" + ex); }
        }
        return (result, usageText);
    }

    /// <summary>Medium2：一次 run 结束后统一入账（设置累加 + 去抖落盘 + 返回摘要），只供 RunTranslationWithUsageAccountingAsync 的 finally 调用。</summary>
    private string RecordRunTranslationUsage(TranslationService service)
    {
        if (!AccumulateRunTranslationUsage(Settings, service)) return "";
        SaveSettingsDebounced();
        return FormatRunTranslationUsageSummary(Settings, service, Settings.GetProvider(Settings.ProviderId));
    }

    private async Task StartQueueAsync()
    {
        var pending = TranslationQueue.Where(q => q.Enabled && q.Status is "待处理" or "失败" or "已取消").ToList();
        if (pending.Count == 0) { Ui.Info("队列里没有待处理任务。"); return; }
        var needsTranslate = pending.Any(q => q.Mode != "apply");
        if (needsTranslate && !PrepareTranslation()) return;
        if (!Ui.Confirm($"开始执行队列：{pending.Count} 个任务（{pending.Count(q => q.Mode != "apply")} 个翻译 / " +
                        $"{pending.Count(q => q.Mode == "apply")} 个回写）。\n可随时点「停止」中断。")) return;

        using var queueBusy = AcquireBusy("翻译队列");
        BusyText = "队列执行中…"; ProgressPercent = 0;
        _cts = new CancellationTokenSource();
        var service = new TranslationService();
        BeginTaskControl(service, null);
        var budgetStopped = false;
        int index = 0;
        try
        {
            foreach (var item in pending)
            {
                _cts.Token.ThrowIfCancellationRequested();
                await WaitTaskControlGateAsync(_cts.Token);
                // P1-B：队列每项开始前重新做预算预检，避免下一项先发出至少一批请求才发现已超预算。
                if (UsageLedger.IsBudgetReached(Settings))
                {
                    budgetStopped = true;
                    throw new OperationCanceledException("累计 token 已达到预算上限，队列停止。");
                }
                index++;
                var sw = System.Diagnostics.Stopwatch.StartNew();
                void Record(string result) => RecordQueueHistory(item, result, sw);
                var game = Games.FirstOrDefault(g => g.Id == item.GameId) ??
                           (SelectedGame?.Id == item.GameId ? SelectedGame : null);
                if (game is null) { item.Status = "游戏不在库中"; Record(item.Status); continue; }

                // F-20：读取项目是不可中断的非翻译步骤，计入暂停门在途；暂停请求等它结束后才真正生效。
                var project = Project is not null && Project.GameId == item.GameId
                    ? Project
                    : await RunTaskControlInFlightStepAsync("读取项目",
                        () => Task.Run(() => ProjectStore.Load(item.GameId)), _cts.Token,
                        loaded =>
                        {
                            if (loaded is not null) SetTaskControlProject(loaded);
                            // 加载为空（项目缺失/读取失败）时没有可落盘的新项目：不让暂停落盘误保存上一项的项目。
                            else lock (_taskControlSync) _taskControlRunActive = false;
                        });
                if (project is null) { item.Status = "还没有提取文本"; Record(item.Status); continue; }

                SetTaskControlProject(project);
                // F-20：项目就绪后、进入回写/翻译前再过一次暂停门（暂停落在加载步骤上时在这里停住）。
                await WaitTaskControlGateAsync(_cts.Token);
                var files = item.MapIds.Select(MapCatalog.FileNameOf).ToHashSet(StringComparer.OrdinalIgnoreCase);
                bool InFiles(Segment s) => files.Any(f => s.File.EndsWith(f, StringComparison.OrdinalIgnoreCase));

                if (item.Mode == "apply")
                {
                    var ready = project.Segments
                        .Where(s => !s.Excluded && s.HasTranslation && s.Original != s.Translated && InFiles(s)).ToList();
                    item.Total = ready.Count;
                    if (ready.Count == 0) { item.Status = "没有可回写内容"; Record(item.Status); continue; }
                    var adapter = EngineRegistry.Get(game.EngineId);
                    if (!adapter.CanPatch) { item.Status = game.EngineName + " 不支持回写"; Record(item.Status); continue; }
                    item.Status = $"回写 0/{ready.Count}";
                    BusyText = $"[{index}/{pending.Count}] {item.Label} 回写 {ready.Count} 处";
                    // F-20：回写（预览确认/备份/写文件/保存项目）作为不可中断在途步骤；完成前不显示“已暂停”、不触发 Drained。
                    var result = await RunTaskControlInFlightStepAsync("回写",
                        () => PreviewAndApplyAsync(game, project, InFiles, item.Label, false, _cts.Token), _cts.Token);
                    if (result is null) { item.Status = "未写回"; Record(item.Status); continue; }
                    item.Done = result.ValuesChanged;
                    item.Status = result.Summary;
                    Record(result.Summary);
                    if (game.Id == SelectedGame?.Id)
                    {
                        Backups.Clear();
                        RefreshBackupList();
                    }
                    continue;
                }

                var selector = new Func<Segment, bool>(s => IsPending(s, RetryFailed) && InFiles(s));
                var total = project.Segments.Count(selector);
                item.Total = total; item.Done = 0;
                if (total == 0) { item.Status = "已翻完（0 条）"; Record(item.Status); continue; }
                item.Status = $"翻译中 0/{total}";
                BusyText = $"[{index}/{pending.Count}] {item.GameName} {item.Label} 0/{total}";
                var progress = new Progress<TranslationProgress>(p =>
                {
                    item.Done = p.Done;
                    item.Status = $"翻译中 {p.Done}/{p.Total}" + (p.Failed > 0 ? $"（失败 {p.Failed}）" : "");
                    ProgressPercent = p.Percent;
                    BusyText = $"[{index}/{pending.Count}] {item.GameName} {item.Label} {p.Done}/{p.Total}";
                    if (IsUsageBudgetReached(Settings.UsagePromptTokensTotal + Settings.UsageCompletionTokensTotal + service.RunTotalTokens, Settings.UsageBudgetTokens) &&
                        _cts is { IsCancellationRequested: false })
                    {
                        budgetStopped = true;
                        _cts.Cancel();
                    }
                });
                // Medium2：保存失败/取消/异常时本次 run 已产生的 usage 也必须在退出时入账且只入账一次。
                var (_, queueUsage) = await RunTranslationWithUsageAccountingAsync(
                    () => service.RunAsync(project, Settings, Glossary, Cache, selector, progress, _cts.Token, checkpoint: RequestTranslationSave),
                    () => RecordRunTranslationUsage(service));
                item.Status = $"完成（{project.Segments.Count(s => InFiles(s) && s.HasTranslation)} 条已译）" + (queueUsage.Length > 0 ? " · " + queueUsage : "");

                if (item.GameId == Project?.GameId)
                {
                    RefreshStats();
                    ApplyFilter();
                }

                if (Settings.AutoApplyAfterQueue)
                {
                    // F-20：自动回写前先过暂停门；写回本身同样作为不可中断在途步骤。
                    await WaitTaskControlGateAsync(_cts.Token);
                    var adapter = EngineRegistry.Get(game.EngineId);
                    var ready = project.Segments
                        .Where(s => !s.Excluded && s.HasTranslation && s.Original != s.Translated && InFiles(s)).ToList();
                    if (adapter.CanPatch && ready.Count > 0)
                    {
                        item.Status = "自动回写中…";
                        BusyText = $"[{index}/{pending.Count}] {item.Label} 自动回写 {ready.Count} 处";
                        var result = await RunTaskControlInFlightStepAsync("回写",
                            () => PreviewAndApplyAsync(game, project, InFiles, item.Label, false, _cts.Token), _cts.Token);
                        if (result is null) { item.Status = "未写回"; Record(item.Status); continue; }
                        item.Status = "完成 + " + result.Summary;
                        if (game.Id == SelectedGame?.Id) RefreshBackupList();
                    }
                }
                Record(item.Status);
            }
            StatusText = "队列执行完成";
        }
        catch (ProjectSaveFailedException ex)
        {
            // 保存失败/外部版本冲突：绝不能让队列显示“完成/已完成的部分已保存”。
            foreach (var q in pending.Where(q => q.Status.StartsWith("翻译中") || q.Status.StartsWith("回写") || q.Status == "待处理"))
                q.Status = "保存失败";
            Log.Error(ex.ToString());
            StatusText = "队列已停止：翻译结果保存失败或被外部版本冲突拒绝，磁盘未被覆盖";
            BusyText = "保存失败";
            Ui.Error("翻译结果保存失败：" + ex.Message);
        }
        catch (OperationCanceledException)
        {
            if (service.BudgetStopped) budgetStopped = true;
            foreach (var q in pending.Where(q => q.Status.StartsWith("翻译中") || q.Status.StartsWith("回写") || q.Status == "待处理"))
                q.Status = "已取消";
            if (budgetStopped)
            {
                StatusText = "已达 token 预算上限，队列已停止（已完成的部分已保存）";
                Ui.Info($"累计 token 已达到预算上限（预算 {Settings.UsageBudgetTokens:N0}），队列翻译已停止；已完成的部分已保存。");
            }
            else StatusText = "队列已停止（已完成的部分已保存）";
        }
        catch (Exception ex)
        {
            Log.Error(ex.ToString());
            Ui.Error("队列执行失败：" + ex.Message);
        }
        finally
        {
            await EndTaskControlAsync();
            SaveQueue();
            _cts?.Dispose(); _cts = null;
        }
    }

    private async Task RunTranslationAsync(Func<Segment, bool> selector, string label)
    {
        var project = Project!;
        var provider = TranslationProviders.Create(Settings.ProviderId);
        var targets = project.Segments.Count(selector);
        if (targets == 0) { Ui.Info("没有待翻译的条目。"); return; }
        var chars = project.Segments.Where(selector).Sum(s => s.Original.Length);
        if (!Ui.Confirm($"{label}：将用「{provider.Name}」翻译 {targets} 条文本（约 {chars:N0} 字符）。\n继续吗？")) return;

        var sw = System.Diagnostics.Stopwatch.StartNew();
        var failedBefore = project.FailedCount;
        using var translateBusy = AcquireBusy("翻译");
        BusyText = "翻译中…"; ProgressPercent = 0;
        _cts = new CancellationTokenSource();
        var budgetStopped = false;
        project.SourceLang = Settings.SourceLang;
        project.TargetLang = Settings.TargetLang;
        project.ProviderId = Settings.ProviderId;
        var service = new TranslationService();
        BeginTaskControl(service, project);
        try
        {
            var lastUiProgress = 0L;
            var progress = new Progress<TranslationProgress>(p =>
            {
                if (IsUsageBudgetReached(Settings.UsagePromptTokensTotal + Settings.UsageCompletionTokensTotal + service.RunTotalTokens, Settings.UsageBudgetTokens) &&
                    _cts is { IsCancellationRequested: false })
                {
                    budgetStopped = true;
                    _cts.Cancel();
                }
                // 极速缓存命中/本地模型会短时间回报大量 chunk：UI 刷新合并到约 120ms 一次，末尾必刷新。
                var now = Environment.TickCount64;
                if (now - lastUiProgress < 120 && p.Done < p.Total) return;
                lastUiProgress = now;
                ProgressPercent = p.Percent;
                BusyText = $"{p.Message} — {p.Done}/{p.Total}" + (p.Failed > 0 ? $"（失败 {p.Failed}）" : "");
                StatsTextRefresh();
                RefreshProjectProgress();
            });

            // Medium2：成功/保存失败/取消/异常退出时，本次 run 已产生的 usage 统一在 finally 入账且只记一次。
            var (_, usageText) = await RunTranslationWithUsageAccountingAsync(
                () => service.RunAsync(project, Settings, Glossary, Cache, selector, progress, _cts.Token, checkpoint: RequestTranslationSave),
                () => RecordRunTranslationUsage(service));

            if (project.DoneCount > 0) _lastTranslationCompleted = true;
            RefreshStats();
            RefreshProjectProgress();
            // 每个请求的耗时：慢的排前面，方便看出是哪个文件把模型卡住了
            var timings = service.ChunkTimings;
            var slowest = timings.OrderByDescending(x => x.Ms).FirstOrDefault();
            var timingText = timings.Count == 0
                ? ""
                : $"（{timings.Count} 个请求，最慢 {slowest!.SecondsText} · {slowest.Scope}）";
            LastTimingSummary = timings.Count == 0
                ? ""
                : string.Join("\n", timings.OrderByDescending(x => x.Ms).Take(6).Select(x => x.Display));
            var elapsed = sw.Elapsed.TotalSeconds;
            var rate = elapsed > 0.5 ? $"，{project.DoneCount / elapsed:0.0} 条/秒" : "";
            StatusText = $"翻译完成：{project.DoneCount}/{project.Total}" + timingText + rate + (usageText.Length > 0 ? " · " + usageText : "");
            if (project.FailedCount > 0)
                Ui.Info($"有 {project.FailedCount} 条翻译失败，可在列表中筛选“失败”查看原因。");
        }
        catch (ProjectSaveFailedException ex)
        {
            // 保存失败/外部版本冲突：不得更新为“翻译完成”，也不得走取消分支的“已完成的部分已保存”。
            Log.Error(ex.ToString());
            StatusText = "翻译结果保存失败或被外部版本冲突拒绝，磁盘未被覆盖";
            BusyText = "保存失败";
            Ui.Error("翻译结果保存失败：" + ex.Message);
        }
        catch (OperationCanceledException)
        {
            if (service.BudgetStopped) budgetStopped = true;
            if (budgetStopped)
            {
                StatusText = "已达 token 预算上限，已停止翻译（已完成的部分已保存）";
                Ui.Info($"累计 token 已达到预算上限（预算 {Settings.UsageBudgetTokens:N0}），翻译已停止；已完成的部分已保存。");
            }
            else StatusText = "已停止翻译（已完成的部分已保存）";
        }
        catch (Exception ex)
        {
            Log.Error(ex.ToString());
            Ui.Error("翻译失败：" + ex.Message);
        }
        finally
        {
            await EndTaskControlAsync();
            _cts?.Dispose(); _cts = null;
            ApplyFilter();
            // 翻译过程会累计术语命中次数，刷新一下表格（顺手把命中次数落盘）
            if (Settings.UseGlossary)
            {
                try
                {
                    Glossary.Save();
                    ReloadGlossary();
                }
                catch { }
            }
        }
    }

    private void Stop()
    {
        OnTaskControlStopRequested();
        _cts?.Cancel();
        StatusText = "正在停止…";
    }

    // ───────────── 回写 / 还原 / 覆盖 ─────────────

    private async Task ApplyAsync() => await ApplyCoreAsync(null, "全部已翻译条目", askConfirm: true);

    private async Task ApplyMapAsync()
    {
        if (SelectedMap is null) { Ui.Info("没有可选择的地图（缺 MapInfos.json）。"); return; }
        await ApplyCoreAsync(s => s.File.EndsWith(SelectedMap.FileName, StringComparison.OrdinalIgnoreCase),
            $"{SelectedMap.Display}（只写这一张地图）", askConfirm: true);
    }

    internal async Task ApplyCoreAsync(Func<Segment, bool>? filter, string scopeText, bool askConfirm)
    {
        var project = Project;
        var game = SelectedGame;
        if (project is null || game is null) return;
        var adapter = EngineRegistry.Get(game.EngineId);
        if (!adapter.CanPatch)
        {
            if (askConfirm) Ui.Info($"{game.EngineName} 当前只支持导出译文。");
            return;
        }

        using var applyBusy = AcquireBusy("回写");
        BusyText = "正在检查游戏文件…";
        try
        {
            var result = await PreviewAndApplyAsync(game, project, filter, scopeText, true, CancellationToken.None);
            if (result is null) return;
            if (SelectedGame != game) return;
            RefreshBackupList();
            RefreshStats();
            StatusText = result.Summary;
            _justApplied = result.FilesChanged > 0;
            RefreshPipeline();
            if (result.Warnings.Count > 0)
                Ui.Info(result.Summary + "\n\n" + string.Join("\n", result.Warnings.Take(10)));
        }
        catch (Exception ex)
        {
            Log.Error(ex.ToString());
            Ui.Error("回写失败：" + ex.Message);
        }
    }

    private async Task<PatchResult?> PreviewAndApplyAsync(GameEntry game, TranslationProject project,
        Func<Segment, bool>? filter, string scopeText, bool requireSelection, CancellationToken ct)
    {
        var adapter = EngineRegistry.Get(game.EngineId);
        var target = new TranslationProject { GameId = game.Id, EngineId = game.EngineId };
        var skipped = new List<string>();
        foreach (var seg in project.Segments.Where(s => filter is null || filter(s)))
        {
            var reason = seg.Excluded ? "已排除" : !seg.HasTranslation ? "缺少译文" :
                seg.Translated == seg.Original ? "译文与原文相同" : null;
            if (reason is null) target.Segments.Add(seg);
            else skipped.Add($"{reason}　{seg.File} · {seg.Locator}　{seg.Original}");
        }

        var preview = await Task.Run(() => adapter.Apply(game, target,
            new PatchOptions { PreviewOnly = true }, null, ct));
        ct.ThrowIfCancellationRequested();
        if (requireSelection && (SelectedGame != game || Project != project)) return null;
        if (!Ui.ConfirmPatch(game.DisplayTitle + " · " + scopeText, preview, skipped)) return null;
        if (preview.ChangedPaths.Count == 0) return null;
        ct.ThrowIfCancellationRequested();

        BusyText = "正在备份并写回…";
        // 文件夹内的无效条目可能属于完全不会修改的文件，只备份预演确认的物理文件。
        var manifest = await Task.Run(() => Backup.Create(game, preview.ChangedPaths, "patch", "翻译回写前备份"));
        if (manifest.Files.Count != preview.ChangedPaths.Count)
            throw new IOException("预览后部分文件已消失，请重新预览。");
        project.LastPatchBackupId = manifest.Id;
        if (!await ProjectSaveQueue.Enqueue(project, "before-patch"))
            throw new IOException("保存项目回写备份标记失败，已中止写回（未改游戏文件）。");
        if (SelectedGame == game) RefreshBackupList();
        var result = await Task.Run(() => adapter.Apply(game, target, new PatchOptions
        {
            CreateBackup = false, PreparedBackupId = manifest.Id, ApprovedPaths = preview.ChangedPaths
        }, null, CancellationToken.None));
        if (result.FilesChanged > 0)
        {
            result.BackupId = manifest.Id;
        }
        return result;
    }

    /// <summary>刷新回写备份列表 + 占用文案。</summary>
    public void RefreshBackupList()
    {
        if (System.Windows.Application.Current is not null && _uiDispatcher is not null)
        {
            var game = SelectedGame;
            var version = ++_backupRefreshVersion;
            Backups.Clear();
            SaveBackups.Clear();
            if (game is null) { BackupUsageText = "暂无备份"; NotifyBackupMeta(); return; }
            _ = RefreshBackupListAsync(game.Id, version);
            return;
        }
        RefreshBackupListSync();
    }

    private int _backupRefreshVersion;

    private async Task RefreshBackupListAsync(string gameId, int version)
    {
        try
        {
            var (manifests, saves, usage) = await Task.Run(() =>
            {
                var b = Backup.List(gameId);
                var s = Backup.ListSaveBackups(gameId);
                var u = Backup.Usage(gameId);
                return (b, s, u);
            }).ConfigureAwait(false);
            var dispatcher = _uiDispatcher;
            if (dispatcher is null) return;
            await dispatcher.InvokeAsync(() =>
            {
                if (version != _backupRefreshVersion || !string.Equals(SelectedGame?.Id, gameId, StringComparison.Ordinal)) return;
                Backups.Clear();
                foreach (var b in manifests) Backups.Add(b);
                SaveBackups.Clear();
                foreach (var s in saves) SaveBackups.Add(s);
                Backup.KeepCount = Math.Max(0, Settings.BackupKeepCount);
                NotifyBackupMeta();
                BackupUsageText = usage.Count == 0 ? "暂无备份" : usage.Summary;
            }, DispatcherPriority.Background);
        }
        catch (Exception ex) { GTBox.Core.Log.Warn("后台刷新备份清单失败：" + ex.Message); }
    }

    private void NotifyBackupMeta()
    {
        OnPropertyChanged(nameof(HasPatchBackup));
        UndoPatchCommand.RaiseCanExecuteChanged();
    }

    private void RefreshBackupListSync()
    {
        Backups.Clear();
        SaveBackups.Clear();
        if (SelectedGame is null) { BackupUsageText = "暂无备份"; return; }
        foreach (var b in Backup.List(SelectedGame.Id)) Backups.Add(b);
        foreach (var s in Backup.ListSaveBackups(SelectedGame.Id)) SaveBackups.Add(s);
        Backup.KeepCount = Math.Max(0, Settings.BackupKeepCount);
        NotifyBackupMeta();
        var usage = Backup.Usage(SelectedGame.Id);
        BackupUsageText = usage.Count == 0 ? "暂无备份" : usage.Summary;
    }

    /// <summary>删除一份回写备份（blob 按引用计数回收）。</summary>
    public void DeleteBackup(BackupManifest manifest)
    {
        if (SelectedGame is null || Busy) return;
        if (!Ui.Confirm("删除 " + manifest.CreatedText + " 的备份？（" + manifest.Files.Count + " 个文件）\n\n删了就不能用它还原了。")) return;
        var ok = Backup.DeleteBackup(SelectedGame.Id, manifest.Id);
        RefreshBackupList();
        StatusText = ok ? "已删除备份 " + manifest.Id : "删除备份失败";
        if (!ok) Ui.Error("删除失败：文件可能被占用，稍后再试。");
    }

    /// <summary>清空当前游戏的全部回写备份。</summary>
    public void ClearBackups()
    {
        if (SelectedGame is null || Busy) return;
        if (Backups.Count == 0) { Ui.Info("当前游戏没有回写备份。"); return; }
        if (!Ui.Confirm("清空「" + SelectedGame.DisplayTitle + "」的全部 " + Backups.Count + " 份回写备份？\n\n清空后无法再用这些备份还原游戏文件。")) return;
        var ok = Backup.DeleteAll(SelectedGame.Id);
        RefreshBackupList();
        StatusText = ok ? "已清空备份" : "清空备份失败";
        if (!ok) Ui.Error("清空失败：文件可能被占用，稍后再试。");
    }

    /// <summary>手动清理旧备份（保留设置里的份数）。</summary>
    public void PruneBackups()
    {
        if (SelectedGame is null || Busy) return;
        var keep = Math.Max(1, Settings.BackupKeepCount);
        if (Backups.Count <= keep) { Ui.Info("当前只有 " + Backups.Count + " 份，不用清理（保留 " + keep + " 份）。"); return; }
        if (!Ui.Confirm("保留最近 " + keep + " 份，删除其余 " + (Backups.Count - keep) + " 份旧备份？")) return;
        Backup.Prune(SelectedGame.Id, keep);
        RefreshBackupList();
        StatusText = "已清理旧备份（保留 " + keep + " 份）";
    }

    public async Task RestoreBackupAsync(BackupManifest manifest)
    {
        if (SelectedGame is null || Busy) return;
        var game = SelectedGame;
        var project = Project;
        if (!Ui.Confirm($"还原到 {manifest.CreatedText} 的备份？\n将覆盖 {manifest.Files.Count} 个游戏文件。")) return;
        using var restoreBusy = AcquireBusy("备份还原");
        BusyText = "正在还原…";
        try
        {
            var (ok, msg) = await Task.Run(() => Backup.Restore(game, manifest.Id));
            if (ok && project?.LastPatchBackupId != null)
            {
                project.LastPatchBackupId = null;
                await ProjectSaveQueue.Enqueue(project, "restore-patch");
                _justApplied = false;
                RefreshBackupList();
                RefreshPipeline();
            }
            if (ok) Ui.Info(msg); else Ui.Error(msg);
            StatusText = msg;
        }
        catch { throw; }
    }

    /// <summary>只还原备份里的一个文件（其它文件不动）。</summary>
    public async Task RestoreBackupFileAsync(BackupManifest manifest, string relativePath)
    {
        if (SelectedGame is null || Busy) return;
        if (string.IsNullOrWhiteSpace(relativePath)) return;
        var game = SelectedGame;
        if (!Ui.Confirm($"只还原这一个文件？\n\n{relativePath}\n\n这份备份里其它文件不会动。")) return;
        using var restoreFileBusy = AcquireBusy("备份还原单文件");
        BusyText = "正在还原单个文件…";
        try
        {
            var (ok, msg) = await Task.Run(() => Backup.Restore(game, manifest.Id, new[] { relativePath }));
            if (ok) Ui.Info(msg); else Ui.Error(msg);
            StatusText = msg;
        }
        catch { throw; }
    }


    internal async Task UndoPatchAsync()
    {
        var id = Project?.LastPatchBackupId;
        var manifest = Backups.FirstOrDefault(b => b.Id == id);
        if (manifest != null) await RestoreBackupAsync(manifest);
    }

    private async Task RestoreLatestAsync()
    {
        if (SelectedGame is null) return;
        var latest = Backups.FirstOrDefault();
        if (latest is null) { Ui.Info("这个游戏还没有备份记录。"); return; }
        await RestoreBackupAsync(latest);
    }

    private bool OverlaySupported => SelectedGame != null && EngineRegistry.Get(SelectedGame.EngineId) is IRuntimeOverlay;

    private async Task InstallOverlayAsync()
    {
        if (Project is null || SelectedGame is null) return;
        if (EngineRegistry.Get(SelectedGame.EngineId) is not IRuntimeOverlay overlay)
        {
            Ui.Info("写插件只有 RPG Maker MV/MZ 支持。其它引擎请用「提取 → 翻译 → 回写」。");
            return;
        }
        var ready = Project.Segments.Count(s => !s.Excluded && s.HasTranslation);
        if (ready == 0) { Ui.Info("还没有已翻译的条目。"); return; }

        // D：注入已经是默认路径，写插件降级为「旧方式」——先劝一次，用户坚持才写文件
        var canInject = RuntimeHostPlanner.Plan(SelectedGame).Supported;
        if (canInject)
        {
            var stillWrite = Ui.Confirm(
                $"「{SelectedGame.DisplayTitle}」现在可以直接用「▶ 运行（注入）」：\n" +
                "· 边玩边翻，游戏文件一个字节都不改\n" +
                "· 不用每次卸载，关掉就恢复原样\n\n" +
                $"而「写插件」会往游戏目录写文件：\n" +
                $"· 生成 js/plugins 里的插件并改 plugins.js（{ready} 条译文）\n" +
                "· 下次还得记得卸载\n\n" +
                "仍然要写插件吗？（选“否”就用注入运行）");
            if (!stillWrite) return;
        }

        if (!Ui.Confirm($"安装运行时覆盖（旧方式）：\n· 生成 GTBoxTranslations.json（{ready} 条）\n· 在 js/plugins 里放一个只读插件并注册\n· 不修改 data/*.json\n\n卸载时可完全还原。继续吗？")) return;

        using var installOverlayBusy = AcquireBusy("安装运行时覆盖");
        BusyText = "安装运行时覆盖…";
        try
        {
            var (ok, msg) = await Task.Run(() => overlay.InstallOverlay(SelectedGame, Project));
            if (ok) { Ui.Info(msg); StatusText = msg; } else { Ui.Error(msg); StatusText = msg; }
        }
        catch { throw; }
    }

    private async Task UninstallOverlayAsync()
    {
        if (SelectedGame is null) return;
        if (EngineRegistry.Get(SelectedGame.EngineId) is not IRuntimeOverlay overlay) { Ui.Info("当前引擎不支持运行时覆盖。"); return; }
        if (!Ui.Confirm("卸载运行时覆盖并还原 plugins.js？")) return;
        using var uninstallOverlayBusy = AcquireBusy("卸载运行时覆盖");
        try
        {
            var (ok, msg) = await Task.Run(() => overlay.UninstallOverlay(SelectedGame));
            if (ok) Ui.Info(msg); else Ui.Error(msg);
            StatusText = msg;
        }
        catch { throw; }
    }

    // ───────────── 导出 / 导入 ─────────────

    /// <summary>源语言本身是中日韩时，用"原文里有汉字"判断是否被翻译过没有意义。</summary>
    internal static bool IsCjkLanguage(string code)
        => code.StartsWith("ja", StringComparison.OrdinalIgnoreCase) ||
           code.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ||
           code.StartsWith("ko", StringComparison.OrdinalIgnoreCase);

    internal static bool HasCjk(string text)
    {
        foreach (var c in text)
            if ((c >= '\u3040' && c <= '\u30FF') || (c >= '\u4E00' && c <= '\u9FFF') || (c >= '\uAC00' && c <= '\uD7AF'))
                return true;
        return false;
    }

    private async Task ImportAsync()
    {
        if (Project is null)
        {
            Ui.Info("还没有选中游戏的翻译项目。\n\n先在游戏库选中游戏、点「提取」把原文读出来，再导入译文。");
            return;
        }
        if (Project.Segments.Count == 0)
        {
            Ui.Info("当前游戏还没有提取到任何原文（0 条），所以没有东西可以匹配。\n\n先点「提取」，再导入译文。");
            return;
        }

        var path = Ui.PickFile("译文文件|*.json;*.csv|所有文件|*.*", "选择要导入的译文文件");
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            var res = await Task.Run(() => PortableText.Import(Project, path));
            await ProjectSaveQueue.Enqueue(Project, "import");
            ApplyFilter();
            RefreshStats();
            StatusText = "导入：" + res.Summary;
            if (res.Updated > 0 || res.Matched > 0)
            {
                Ui.Info("导入完成。" + res.Summary);
                return;
            }

            // 一条都没匹配上：把"文件里有什么、项目里有什么"摆出来，不用用户猜
            var (fileCount, sample) = PortableText.PeekKeys(path);
            var projectSample = string.Join("\n", Project.Segments.Take(3)
                .Select(s => "· " + (s.Original.Length > 60 ? s.Original[..60] + "…" : s.Original)));
            var fileSample = sample.Count == 0 ? "（读不出条目）" :
                string.Join("\n", sample.Select(k => "· " + (k.Length > 60 ? k[..60] + "…" : k)));
            // 项目里的原文如果本身就是中文，几乎可以确定是"在译文文件上重新提取"了
            var probe = Project.Segments.Take(200).ToList();
            var looksTranslated = !IsCjkLanguage(Settings.SourceLang) && probe.Count > 0 &&
                                  probe.Count(s => HasCjk(s.Original)) > probe.Count * 0.5;
            var translatedHint = looksTranslated
                ? "\n\n⚠ 当前项目里的原文看起来已经是中文——多半是在已经应用过译文的文件上重新提取了。\n" +
                  "   请先还原原始文件再提取，否则英文译文一条也匹配不上。\n"
                : "";
            Ui.Error($"没有匹配到任何条目。\n\n" +
                     $"文件里：{fileCount} 条\n当前项目：{Project.Segments.Count} 条\n\n" +
                     $"文件前几条：\n{fileSample}\n\n项目前几条：\n{projectSample}{translatedHint}\n\n" +
                     "常见原因：\n" +
                     "· 在已经应用过译文的文件上重新提取了（项目里的原文已经变成中文）——先用还原包/备份恢复原始文件，再提取\n" +
                     "· 选错了游戏（导入只匹配当前选中的那个游戏）\n" +
                     "· 文件是从另一个游戏导出的");
        }
        catch (Exception ex)
        {
            Ui.Error("导入失败：" + ex.Message);
        }
    }

    // ───────────── 存档备份 ─────────────

    private async Task BackupSaveAsync()
    {
        if (SelectedGame is null) return;
        var adapter = EngineRegistry.Get(SelectedGame.EngineId);
        var dir = adapter.FindSaveDirectory(SelectedGame);
        if (dir is null)
        {
            dir = Ui.PickFolder("没有自动找到存档目录，请手动选择（通常是游戏目录下的 save / savedata）");
            if (string.IsNullOrWhiteSpace(dir)) return;
        }
        using var backupSaveBusy = AcquireBusy("备份存档");
        BusyText = "正在备份存档…";
        try
        {
            var info = await Task.Run(() => Backup.CreateSaveBackup(SelectedGame, dir, $"手动备份 {DateTime.Now:MM-dd HH:mm}"));
            if (info is null) { Ui.Error("备份失败：目录不可读"); return; }
            SaveBackups.Clear();
            foreach (var s in Backup.ListSaveBackups(SelectedGame.Id)) SaveBackups.Add(s);
            StatusText = $"存档已备份（{info.SizeText}）";
        }
        catch { throw; }
    }

    public async Task RestoreSaveAsync(SaveBackupInfo info)
    {
        if (SelectedGame is null) return;
        var adapter = EngineRegistry.Get(SelectedGame.EngineId);
        var dir = adapter.FindSaveDirectory(SelectedGame);
        if (dir is null)
        {
            dir = Ui.PickFolder("请选择要恢复到的存档目录");
            if (string.IsNullOrWhiteSpace(dir)) return;
        }
        if (!Ui.Confirm($"把 {info.CreatedText} 的存档恢复到：\n{dir}\n\n同名文件会被覆盖。")) return;
        using var restoreSaveBusy = AcquireBusy("恢复存档备份");
        try
        {
            var (ok, msg) = await Task.Run(() => Backup.RestoreSaveBackup(SelectedGame, info, dir));
            if (ok) Ui.Info(msg); else Ui.Error(msg);
            StatusText = msg;
        }
        catch { throw; }
    }

    // ───────────── 术语表 / 设置 ─────────────

    private void ExportGlossaryCsv()
    {
        var path = Ui.SaveFile("CSV 文件|*.csv", "glossary.csv", "导出术语表");
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            File.WriteAllText(path, GlossaryCsv.Export(Glossary.Entries), new UTF8Encoding(true));
            StatusText = $"已导出 {Glossary.Entries.Count} 条术语";
            Ui.Info($"已导出 {Glossary.Entries.Count} 条术语到：\n{path}\n\n列：原文,译文,区分大小写,启用,作用范围");
        }
        catch (Exception ex) { Ui.Error("导出失败：" + ex.Message); }
    }

    private async Task ImportGlossaryCsvAsync()
    {
        var path = Ui.PickFile("CSV 文件|*.csv", "导入术语表");
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            var text = await File.ReadAllTextAsync(path);
            var (entries, errors) = GlossaryCsv.Import(text);
            var scoped = GlossaryImport.FilterByScope(entries, Settings.GlossaryImportScope, SelectedGame?.Id);
            var plan = GlossaryImport.Plan(scoped, Glossary.Entries, GlossaryImportAddOnly);

            var lines = new List<string>
            {
                $"读取 {entries.Count} 条，按范围筛选后 {scoped.Count} 条（解析问题 {errors.Count} 处）",
                $"新增 {plan.Added.Count} 条",
                $"更新 {plan.Updated.Count} 条" + (plan.SkippedUpdates > 0 ? $"（只新增模式跳过 {plan.SkippedUpdates} 条）" : ""),
                $"无变化 {plan.Unchanged} 条"
            };
            if (errors.Count > 0) lines.Add("跳过：" + string.Join("；", errors.Take(3)) + (errors.Count > 3 ? " …" : ""));

            if (plan.Added.Count + plan.Updated.Count == 0)
            {
                Ui.Info("没有可导入的变化。\n\n" + string.Join("\n", lines));
                return;
            }
            if (!Ui.Confirm(string.Join("\n", lines) + "\n\n确认导入吗？（先看清单再落盘）")) return;

            foreach (var e in plan.Added) Glossary.Entries.Add(e);
            foreach (var e in plan.Updated)
            {
                var existing = Glossary.Entries.FirstOrDefault(x => x.Source == e.Source && x.GameId == e.GameId);
                if (existing is null) continue;
                existing.Target = e.Target;
                existing.Enabled = e.Enabled;
                existing.CaseSensitive = e.CaseSensitive;
            }
            Glossary.Save();
            ReloadGlossary();
            StatusText = $"导入术语：新增 {plan.Added.Count}，更新 {plan.Updated.Count}";
            Ui.Info($"导入完成：新增 {plan.Added.Count} 条，更新 {plan.Updated.Count} 条，无变化 {plan.Unchanged} 条。");
        }
        catch (Exception ex) { Ui.Error("导入失败：" + ex.Message); }
    }

    public void DuplicateQueueItem(QueueItem? item)
    {
        if (item is null) return;
        TranslationQueue.Add(new QueueItem
        {
            GameId = item.GameId, GameName = item.GameName, Label = item.Label + " 副本",
            Mode = item.Mode, MapIds = item.MapIds.ToList(), Enabled = item.Enabled
        });
        SaveQueue(); RefreshCommands();
        StatusText = "已复制队列任务";
    }

    public void ToggleQueueItem(QueueItem? item)
    {
        if (item is null) return;
        item.Enabled = !item.Enabled;
        SaveQueue(); RefreshCommands();
        StatusText = item.Enabled ? "已启用该任务" : "已停用该任务";
    }

    public void RemoveQueueItem(QueueItem? item)
    {
        if (item is null) return;
        TranslationQueue.Remove(item);
        SaveQueue(); RefreshCommands();
        StatusText = "已删除队列任务";
    }
    public void MoveQueueWithinGroup(QueueItem? item, int direction)
    {
        if (item is null) return;
        var list = TranslationQueue.ToList();
        if (!QueueOrder.MoveWithinGroup(list, item, q => q.GameLabel, direction)) return;
        TranslationQueue.Clear();
        foreach (var q in list) TranslationQueue.Add(q);
        SaveQueue();
    }

    public void MoveQueueToEdge(QueueItem? item, bool toTop)
    {
        if (item is null) return;
        var list = TranslationQueue.ToList();
        if (!QueueOrder.MoveToGroupEdge(list, item, q => q.GameLabel, toTop)) return;
        TranslationQueue.Clear();
        foreach (var q in list) TranslationQueue.Add(q);
        SaveQueue();
        StatusText = toTop ? "已置顶（组内）" : "已置底（组内）";
    }

    public void SetGlossaryScope(IEnumerable<GlossaryEntry> entries, bool toCurrentGame)
    {
        var list = entries.ToList();
        if (list.Count == 0) { Ui.Info("没有选中任何术语。"); return; }
        var gameId = toCurrentGame ? SelectedGame?.Id ?? "" : "";
        foreach (var e in list) e.GameId = gameId;
        Glossary.Save();
        ApplyGlossaryFilter();
        StatusText = "已设为" + (gameId.Length == 0 ? "全局" : "本游戏") + "：" + list.Count + " 条";
    }

    public void ClearQueueHistory()
    {
        QueueHistory.Clear();
        QueueHistoryStore.Clear();
        StatusText = "队列历史已清空";
    }

    public void SetGlossaryEnabled(IEnumerable<GlossaryEntry> entries, bool enabled)
    {
        var list = entries.ToList();
        if (list.Count == 0) { Ui.Info("没有选中任何术语。"); return; }
        foreach (var e in list) e.Enabled = enabled;
        Glossary.Save();
        ApplyGlossaryFilter();
        StatusText = (enabled ? "已启用 " : "已停用 ") + list.Count + " 条术语";
    }
    public void DeleteGlossaryRange(IEnumerable<GlossaryEntry> entries)
    {
        var list = entries.ToList();
        if (list.Count == 0) { Ui.Info("没有选中任何术语。"); return; }
        if (!Ui.Confirm($"删除选中的 {list.Count} 条术语？")) return;
        foreach (var e in list)
        {
            Glossary.Entries.Remove(e);
            GlossaryEntries.Remove(e);
        }
        ApplyGlossaryFilter();
        Glossary.Save();
        StatusText = $"已删除 {list.Count} 条术语";
    }
    public void SaveQueueNow() => SaveQueue();
    private async Task SuggestGlossaryAsync()
    {
        if (Project is null) { Ui.Info("请先提取文本后再扫描。"); return; }
        using var scanGlossaryBusy = AcquireBusy("扫描候选术语");
        BusyText = "扫描候选术语…";
        try
        {
            await ScanGlossaryAsync(preScan: false);
        }
        catch { throw; }
    }

    private async Task ScanGlossaryAsync(bool preScan)
    {
        if (Project is null) return;
        var segments = Project.Segments;
        var hasTranslation = segments.Any(s => s.HasTranslation);
        var existing = Glossary.Entries
            .Where(e => string.IsNullOrWhiteSpace(e.GameId) || e.GameId == SelectedGame?.Id)
            .Select(e => e.Source)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        // 还没有译文（刚提取完）时允许出现 1 次；已有译文时按设置里的阈值（默认 2）过滤噪音
        var minCount = !hasTranslation ? 1 : Math.Max(1, Settings.GlossaryScanMinCount);
        var all = await Task.Run(() => GlossarySuggester.Suggest(segments, 40, preScan || !hasTranslation,
            null, minCount));
        var suggestions = all.Where(s => !existing.Contains(s.Term)).ToList();
        var skipped = all.Count - suggestions.Count;
        GlossarySuggestions.Clear();
        foreach (var s in suggestions)
            GlossarySuggestions.Add(new GlossarySuggestionRow
            {
                Term = s.Term, Count = s.Count, Kind = s.Kind, Reason = s.Reason,
                Example = s.Example, Target = string.Empty
            });
        GlossaryCandidatesOpen = true;   // 扫描完直接把候选区展开，否则结果藏在折叠条里
        GlossaryCandidatesText = suggestions.Count == 0 ? "候选：0 个" : $"候选：{suggestions.Count} 个";
        if (suggestions.Count == 0)
        {
            StatusText = $"没有找到新候选（已跳过 {skipped} 个已在术语表的词）";
            var why = segments.Count == 0
                ? "这个游戏还没有提取到文本，先到「翻译中心」点提取文本。"
                : segments.All(s => string.IsNullOrWhiteSpace(s.Original))
                    ? "提取到的文本都是空的。"
                    : "这段文本里没有明显的人名/地名/专有名词（纯简体中文或短句较多时会这样），" +
                      "可以手动「新增术语」。";
            Ui.Info("扫描完成：没有找到候选。\n\n" + why);
        }
        else
        {
            StatusText = $"找到 {suggestions.Count} 个候选" +
                         (skipped > 0 ? $"（已跳过 {skipped} 个已在术语表）" : "") +
                         "，已在候选表里，确认译文后点「加入」";
        }
    }

    public void AddSuggestion(GlossarySuggestionRow? row)
    {
        if (row is null || row.Added) return;
        if (Glossary.Entries.Any(e => string.Equals(e.Source, row.Term, StringComparison.OrdinalIgnoreCase)))
        {
            row.Added = true;
            StatusText = $"「{row.Term}」已经在本游戏术语或通用术语里了，请切到对应页签查看。";
            return;
        }

        // 候选是从"当前选中的游戏"里扫出来的 → 默认归到「本游戏术语」；
        // 如果用户正停在「通用术语」页加入，就存成全局。
        // （v1.69.6 及以前这里没设 GameId，结果全存成了全局，本游戏页看不到——这就是"加了却看不到"的根因）
        if (_glossaryTabIndex == 0 && SelectedGame is null)
        {
            GlossaryTabIndex = 1;
            StatusText = "还没选游戏，已切到「通用术语」：这些词会对所有游戏生效";
        }
        var gameId = _glossaryTabIndex == 0 ? SelectedGame?.Id ?? "" : "";

        var target = (row.Target ?? "").Trim();
        // 没填译文先停用（加了也不生效，但留一条方便以后补）；填了才启用
        var enabled = target.Length > 0;
        var entry = new GlossaryEntry
        {
            Source = row.Term,
            Target = target,
            Enabled = enabled,
            GameId = gameId,
            Origin = "候选",
            Category = KindToCategory(row.Kind)
        };
        Glossary.Entries.Add(entry);
        Glossary.Save();

        // 清掉会把它藏起来的筛选：搜索词；以及"只看启用"（新候选没译文时是停用的）
        if (!string.IsNullOrEmpty(GlossarySearch))
        {
            GlossarySearch = "";
            OnPropertyChanged(nameof(GlossarySearch));
        }
        if (!enabled && GlossaryStatusFilterIndex == 1)
        {
            GlossaryStatusFilterIndex = 0;
            OnPropertyChanged(nameof(GlossaryStatusFilterIndex));
        }

        ReloadGlossary();
        row.Added = true;
        var scopeText = gameId.Length == 0 ? "通用术语" : "本游戏术语";
        StatusText = enabled
            ? $"已加入{scopeText}：{row.Term} → {target}"
            : $"已加入{scopeText}「{row.Term}」（还没译文，先停用；填了译文再勾「启用」）";
    }

    /// <summary>候选分类 → 术语分类。</summary>
    public static string KindToCategory(string kind) => kind switch
    {
        "人名" => "人名",
        "地名" => "地名",
        "专有名词" => "专有",
        _ => ""
    };

    private void AddAllSuggestions()
    {
        var todo = GlossarySuggestions.Where(r => !r.Added).ToList();
        if (todo.Count == 0) { Ui.Info("没有可加入的候选。"); return; }

        var gameId = _glossaryTabIndex == 0 ? SelectedGame?.Id ?? "" : "";
        var scopeText = gameId.Length == 0 ? "通用术语（对所有游戏生效）" : $"「{SelectedGame?.Title}」的本游戏术语";
        if (!Ui.Confirm($"把 {todo.Count} 个候选加入{scopeText}？\n\n" +
                        "· 已填译文的候选会直接启用；未填译文的会先停用（不会影响现有翻译结果）\n" +
                        "· 之后可逐条补译文并勾「启用」，或点「翻译术语」批量补\n" +
                        "· 来源会标成「候选」，方便以后筛出来清理"))
            return;
        var beforeCount = Glossary.Entries.Count;
        foreach (var row in todo) AddSuggestion(row);
        var added = Glossary.Entries.Skip(beforeCount).ToList();
        var enabledCount = added.Count(e => e.Enabled);
        var disabledCount = added.Count - enabledCount;
        if (added.Count == 0)
        {
            StatusText = "没有新增候选（都已在术语表中）";
            Ui.Info("没有新增候选：这些词已经在术语表里了。");
            return;
        }
        StatusText = $"已加入 {added.Count} 个候选（{scopeText}）：{enabledCount} 个已填译文并启用，{disabledCount} 个未填译文、先停用";
        Ui.Info($"已加入 {added.Count} 个候选到{scopeText}：{enabledCount} 个已填译文并启用，{disabledCount} 个未填译文、先停用。\n\n" +
                "已填译文的候选现在就能生效；停用的候选填好译文后，在表格里勾「启用」即可；点「翻译术语…」也能批量补译文（补完仍需启用）。");
    }
    private int _newGlossaryScopeIndex;
    public string[] GlossaryScopeOptions { get; } = { "全局", "本游戏" };
    public int NewGlossaryScopeIndex
    {
        get => _newGlossaryScopeIndex;
        set { _newGlossaryScopeIndex = value; OnPropertyChanged(); }
    }

    /// <summary>新增术语后通知界面：滚到新行、选中、直接开始编辑原文。</summary>
    public event Action<GlossaryEntry>? GlossaryEntryAdded;

    private void AddGlossary()
    {
        // 在"本游戏术语"页新增 → 归属本游戏；在"通用术语"页新增 → 全局
        // 没选游戏却停在"本游戏"页时，自动切到"通用"，不然新行会被过滤掉（看起来又像没反应）
        if (_glossaryTabIndex == 0 && SelectedGame is null)
        {
            GlossaryTabIndex = 1;
            StatusText = "还没选游戏，已切到「通用术语」：它对所有游戏生效";
        }
        var gameId = _glossaryTabIndex == 0 ? SelectedGame?.Id ?? "" : "";

        // 之前：新行停用 + 可能被搜索过滤掉 → 点了按钮"什么都没发生"
        if (!string.IsNullOrEmpty(GlossarySearch))
        {
            GlossarySearch = "";
            OnPropertyChanged(nameof(GlossarySearch));
        }

        // 启用但只有原文、没译文时不会生效（ActiveFor 要求 Source+Target 都非空），
        // 所以默认启用是安全的，填完就自动生效，不用再回来勾。
        var entry = new GlossaryEntry { Source = "", Target = "", Enabled = true, GameId = gameId, Origin = "手填" };
        Glossary.Entries.Add(entry);
        GlossaryEntries.Add(entry);
        ClearGlossaryStatus();
        ApplyGlossaryFilter();
        if (gameId.Length == 0 && _glossaryTabIndex == 0)
            StatusText = "还没有选中游戏，这条先存成「通用术语」；选好游戏后可在「更多」→「选中项设为本游戏」中调整作用范围。";
        OnPropertyChanged(nameof(GlossaryEntries));
        GlossaryEntryAdded?.Invoke(entry);
        StatusText = "已新增一条：直接填「原文」，再填「译文」就生效";
    }

    /// <summary>清掉上一次操作的提示（新增/冲突巡检之类）。</summary>
    private void ClearGlossaryStatus()
    {
        UnfulfilledText = "";
        OnPropertyChanged(nameof(GlossaryIncompleteText));
        OnPropertyChanged(nameof(GlossaryOldTargetHint));
    }

    private void RemoveGlossary(GlossaryEntry? entry)
    {
        if (entry is null) return;
        Glossary.Entries.Remove(entry);
        GlossaryEntries.Remove(entry);
        ApplyGlossaryFilter();
        Glossary.Save();
        StatusText = "已删除术语";
    }

    public void ReloadGlossary()
    {
        GlossaryEntries.Clear();
        foreach (var e in Glossary.Entries) GlossaryEntries.Add(e);
        ApplyGlossaryFilter();
        OnPropertyChanged(nameof(GlossaryEntries));
    }

    private void ClearCache()
    {
        if (!Ui.Confirm("清空翻译缓存？之后相同文本会重新请求翻译。")) return;
        Cache.Clear();
        OnPropertyChanged(nameof(CacheStats));
        StatusText = "缓存已清空";
    }

    private void ApplyLanPreset()
    {
        var openai = ProviderOptions.FirstOrDefault(p => p.Id == "openai");
        if (openai != null) SelectedProvider = openai;
        BaseUrl = "http://127.0.0.1:1234/v1";
        if (string.IsNullOrWhiteSpace(ApiKey)) ApiKey = "lm-studio";
        StatusText = "已填入 LM Studio 预设：把 127.0.0.1 换成局域网 IP，点「获取模型」选模型";
        PageIndex = 4;
    }

    private async Task FetchModelsAsync()
    {
        using var fetchModelsBusy = AcquireBusy("获取模型列表");
        BusyText = "获取模型列表…";
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var models = await OpenAiCompatible.ListModelsAsync(http, BaseUrl, ApiKey);
            ModelOptions.Clear();
            foreach (var m in models) ModelOptions.Add(m);
            if (models.Count == 0) { Ui.Info("接口没有返回模型。确认 Base URL 是 …/v1，且 LM Studio 已加载模型。"); return; }
            if (string.IsNullOrWhiteSpace(ModelName) || !models.Contains(ModelName)) ModelName = models[0];
            StatusText = $"获取到 {models.Count} 个模型：{string.Join("、", models.Take(3))}";
        }
        catch (Exception ex)
        {
            Ui.Error("获取模型失败：" + ex.Message +
                     "\n\n检查：Base URL 是否为 http://IP:1234/v1、LM Studio 是否开启 Local Server 并允许局域网、防火墙是否放行 1234。");
        }
    }
    private async Task TestProviderAsync()
    {
        var provider = TranslationProviders.Create(Settings.ProviderId);
        var ps = Settings.GetProvider(Settings.ProviderId);
        if (provider.RequiresApiKey && string.IsNullOrWhiteSpace(ps.ApiKey))
        {
            Ui.Info("请先填写 API Key。");
            return;
        }
        // P1-B：测试连接同样会真实请求模型并计费：预算已达上限时先拦截，成功/失败产生的 usage 在 finally 入总账。
        if (UsageLedger.IsBudgetReached(Settings))
        {
            Ui.Info($"累计 token 已达到预算上限（{UsageLedger.CumulativeTokens(Settings):N0} / {Settings.UsageBudgetTokens:N0}），已阻止测试请求。\n请到「设置」页提高预算上限或清零累计后再试。");
            PageIndex = 4;
            return;
        }
        using var testProviderBusy = AcquireBusy("测试翻译引擎");
        BusyText = "正在测试翻译引擎…";
        ProviderContext? testCtx = null;
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(Math.Max(10, Settings.TimeoutSeconds)) };
            http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "GTBox/1.0");
            var ctx = new ProviderContext
            {
                Settings = ps, Http = http, TimeoutSeconds = Settings.TimeoutSeconds,
                GlossaryHint = UseGlossary ? Glossary.Hint(SelectedGame?.Id) : ""
            };
            testCtx = ctx;
            var sample = Settings.SourceLang == "ja" ? "こんにちは、勇者よ。" : "Hello, hero.";
            var result = await provider.TranslateBatchAsync(new[] { sample }, Settings.SourceLang == "auto" ? "ja" : Settings.SourceLang,
                Settings.TargetLang, ctx, CancellationToken.None);
            StatusText = "测试成功：" + result.FirstOrDefault();
            var elapsed = ctx.LastElapsedMs is { } ms ? ms + " ms" : "?";
            var tokens = ctx.LastTotalTokens is { } tk ? "\n总 tokens：" + tk : "";
            var thinkWarn = ctx.LastReasoningChars > 0
                ? $"\n思考输出：{ctx.LastReasoningChars} 字符（>0 说明思考没关掉，去勾「关闭思考」）"
                : "\n思考输出：0 字符（已关掉或该模型不输出思考）";
            Ui.Info($"引擎「{provider.Name}」可用。\n\n耗时：{elapsed}\nfinish：{ctx.LastFinishReason}"
                    + $"\n正文：{ctx.LastContentChars} 字符" + thinkWarn + tokens
                    + $"\n\n测试原文：{sample}\n返回译文：{result.FirstOrDefault()}");
        }
        catch (Exception ex)
        {
            StatusText = "测试失败";
            Ui.Error($"引擎「{provider.Name}」测试失败：\n{ex.Message}");
        }
        finally
        {
            if (testCtx is not null && UsageLedger.Accumulate(Settings, testCtx))
            {
                try { SaveSettingsDebounced(); RefreshStats(); }
                catch (Exception ex) { Log.Warn("测试连接 usage 入账后刷新失败：" + ex.Message); }
            }
        }
    }

    // ───────────── 字体修复（MV/MZ）─────────────

    private string _fontCoverageText = "选中一个 MV/MZ 游戏后可检测字体。";
    private string _fontFileName = "";
    private string _fontSizeValue = "";

    public string FontCoverageText
    {
        get => _fontCoverageText;
        set { _fontCoverageText = value; OnPropertyChanged(); }
    }

    public string FontFileName
    {
        get => _fontFileName;
        set { _fontFileName = value; OnPropertyChanged(); }
    }

    public string FontSizeValue
    {
        get => _fontSizeValue;
        set { _fontSizeValue = value; OnPropertyChanged(); }
    }

    private bool FontSupported => SelectedGame is { } g && g.EngineId is "mv" or "mz";

    public async Task RefreshFontInfoAsync()
    {
        if (SelectedGame is null)
        {
            FontCoverageText = "选中一个 MV/MZ 游戏后可检测字体。";
            return;
        }
        if (!FontSupported)
        {
            FontCoverageText = $"{SelectedGame.EngineName} 不需要字体修复（目前只处理 MV/MZ 的字体）。";
            return;
        }
        var game = SelectedGame;
        var installed = MvMzFontFix.IsInstalled(game);
        try
        {
            var coverage = await Task.Run(() => MvMzFontFix.Check(game, Project is null
                ? null
                : string.Concat(Project.Segments.Take(200).Select(s => s.Translated))));
            FontCoverageText = (installed ? "【已安装字体修复】" : "【未安装】") + coverage.Summary;
        }
        catch (Exception ex)
        {
            FontCoverageText = "字体检测失败：" + ex.Message;
        }
    }

    private async Task CheckFontAsync() => await RefreshFontInfoAsync();

    private async Task PickFontAsync()
    {
        var file = Ui.PickFile("字体文件|*.ttf;*.otf;*.woff;*.woff2|所有文件|*.*", "选择一个中文字体文件");
        if (string.IsNullOrWhiteSpace(file)) return;
        FontFileName = file;
        await Task.CompletedTask;
    }

    private async Task ApplyFontAsync()
    {
        if (SelectedGame is null) return;
        if (!FontSupported) { Ui.Info("字体修复只支持 RPG Maker MV/MZ。"); return; }
        if (string.IsNullOrWhiteSpace(FontFileName) && string.IsNullOrWhiteSpace(FontSizeValue))
        {
            Ui.Info("请先选择字体文件，或填写字号。");
            return;
        }
        if (!Ui.Confirm($"给《{SelectedGame.Title}》安装字体修复？\n\n· 会在 js/plugins 放一个只读插件\n· 字体复制为 fonts/gtbox-font.<ext>\n· 不改 data、不改 gamefont.css，可随时还原"))
            return;

        using var applyFontBusy = AcquireBusy("安装字体修复");
        BusyText = "安装字体修复…";
        try
        {
            int? size = int.TryParse(FontSizeValue, out var s) && s > 0 ? s : null;
            var options = new FontFixOptions
            {
                FontFilePath = string.IsNullOrWhiteSpace(FontFileName) ? null : FontFileName,
                FontSize = size
            };
            var (ok, msg) = await Task.Run(() => MvMzFontFix.Install(SelectedGame, options));
            if (ok) { Ui.Info(msg); StatusText = msg; } else { Ui.Error(msg); StatusText = msg; }
            await RefreshFontInfoAsync();
        }
        catch { throw; }
    }

    private async Task RemoveFontAsync()
    {
        if (SelectedGame is null) return;
        if (!Ui.Confirm("还原字体设置（删除修复插件与字体文件）？")) return;
        using var removeFontBusy = AcquireBusy("还原字体修复");
        try
        {
            var (ok, msg) = await Task.Run(() => MvMzFontFix.Uninstall(SelectedGame));
            if (ok) Ui.Info(msg); else Ui.Error(msg);
            StatusText = msg;
            await RefreshFontInfoAsync();
        }
        catch { throw; }
    }

    // ───────────── 修改器：存档 ─────────────

    private readonly List<string> _manualSaveDirs = new();
    private SaveFileItem? _selectedSaveFile;
    private RpgMakerSave? _jsonSave;
    private RgssSaveDocument? _rgssSave;
    private string _saveHint = "选中游戏后会自动找存档目录。";
    private string _saveFormatText = "";

    public ObservableCollection<SaveFileItem> SaveFiles { get; } = new();
    public ObservableCollection<SaveField> FilteredSaveFields { get; } = new();
    public ObservableCollection<SaveEditBackup> SaveEditBackups { get; } = new();

    private string _saveFieldSearch = "";
    public string SaveFieldSearch
    {
        get => _saveFieldSearch;
        set { _saveFieldSearch = value; OnPropertyChanged(); ScheduleSaveFieldSearchFilter(); }
    }

    private SaveEditBackup? _selectedSaveBackup;
    public SaveEditBackup? SelectedSaveBackup
    {
        get => _selectedSaveBackup;
        set { _selectedSaveBackup = value; OnPropertyChanged(); RefreshCommands(); }
    }

    private void ApplySaveFieldFilter()
    {
        var q = (SaveFieldSearch ?? "").Trim();
        FilteredSaveFields.Clear();
        foreach (var f in SaveFields.Where(f => q.Length == 0 ||
                     f.Label.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                     f.Path.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                     (f.Value ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)))
            FilteredSaveFields.Add(f);
    }
    public ObservableCollection<MapInfoItem> Maps { get; } = new();
    public ObservableCollection<QueueItem> TranslationQueue { get; } = new();

    /// <summary>表格底部队列状态栏的摘要（队列为空时给一句引导）。</summary>
    public string QueueSummaryText
    {
        get
        {
            var total = TranslationQueue.Count;
            if (total == 0) return "空 · 在下方「翻译队列」里加入地图后再执行";
            var pending = TranslationQueue.Count(q => q.Enabled && q.Status is "待处理" or "失败" or "已取消");
            return $"{pending} 项待执行（共 {total} 项）";
        }
    }
    public ObservableCollection<QueueHistoryEntry> QueueHistory { get; } = new();
    public ObservableCollection<QueueHistoryEntry> FilteredQueueHistory { get; } = new();
    public ObservableCollection<string> HistoryGameOptions { get; } = new() { "全部游戏" };

    private int _historyFilterIndex;
    public int HistoryFilterIndex
    {
        get => _historyFilterIndex;
        set { _historyFilterIndex = value; OnPropertyChanged(); ApplyHistoryFilter(); }
    }

    private ICollectionView? _queueView;
    public ICollectionView QueueView => _queueView ??= CreateQueueView();

    private ICollectionView CreateQueueView()
    {
        var view = CollectionViewSource.GetDefaultView(TranslationQueue);
        view.GroupDescriptions.Clear();
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(QueueItem.GameLabel)));
        return view;
    }
    public ObservableCollection<SaveField> SaveFields { get; } = new();

    private MapInfoItem? _selectedMap;
    public int[] MapBatchOptions { get; } = { 2, 3, 5, 10 };
    private int _mapBatchCountIndex = 1;
    public int MapBatchCountIndex
    {
        get => _mapBatchCountIndex;
        set { _mapBatchCountIndex = Math.Clamp(value, 0, MapBatchOptions.Length - 1); OnPropertyChanged(); OnPropertyChanged(nameof(MapBatchCountText)); }
    }

    public MapInfoItem? SelectedMap
    {
        get => _selectedMap;
        set
        {
            if (ReferenceEquals(_selectedMap, value)) return;
            _selectedMap = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedMapText));
            RefreshCommands();
        }
    }

    public SaveFileItem? SelectedSaveFile
    {
        get => _selectedSaveFile;
        set
        {
            if (ReferenceEquals(_selectedSaveFile, value)) return;
            _selectedSaveFile = value;
            OnPropertyChanged();
            _ = LoadSaveFieldsAsync(value);
            RefreshCommands();
        }
    }

    public string SaveHint
    {
        get => _saveHint;
        set { _saveHint = value; OnPropertyChanged(); }
    }

    public string SaveFormatText
    {
        get => _saveFormatText;
        set { _saveFormatText = value; OnPropertyChanged(); }
    }

    public async Task RefreshMapsAsync()
    {
        Maps.Clear();
        if (SelectedGame is null) return;
        var game = SelectedGame;
        try
        {
            var maps = await Task.Run(() => MapCatalog.Load(game));
            foreach (var m in maps) Maps.Add(m);
            if (Maps.Count == 0) return;
            var current = await Task.Run(() => MapCatalog.CurrentMapFromSaves(game));
            SelectedMap = Maps.FirstOrDefault(m => m.Id == current) ?? Maps[0];
        }
        catch (Exception ex) { Log.Warn("地图列表加载失败：" + ex.Message); }
    }

    public async Task RefreshSavesAsync()
    {
        SaveFiles.Clear();
        SaveFields.Clear();
        _jsonSave = null;
        _rgssSave = null;
        if (SelectedGame is null)
        {
            SaveHint = "先在「游戏库」里选一个游戏。";
            return;
        }
        var game = SelectedGame;
        var items = await Task.Run(() => SaveLocator.List(game));
        foreach (var i in items) SaveFiles.Add(i);
        SaveEditBackups.Clear();
        foreach (var b in SaveBackup.List(game.Id)) SaveEditBackups.Add(b);

        SaveHint = items.Count == 0
            ? $"没有在常见位置找到存档（{GameTitle}）。可以点「选择存档文件夹」手动指定。"
            : $"找到 {items.Count} 个存档。改之前会自动备份。";
        if (SaveFiles.Count > 0) SelectedSaveFile = SaveFiles[0];
    }

    private async Task LoadSaveFieldsAsync(SaveFileItem? item)
    {
        SaveFields.Clear();
        _jsonSave = null;
        _rgssSave = null;
        if (item is null) { SaveFormatText = ""; return; }
        var game = SelectedGame;
        try
        {
            if (RgssSaveDocument.IsRgssSave(item.Path))
            {
                var names = game is null ? null : await Task.Run(() => RgssDataNames.Load(game.RootDir));
                var doc = await Task.Run(() => RgssSaveDocument.Load(item.Path));
                _rgssSave = doc;
                var fields = doc.Scan(names);
                foreach (var f in fields) SaveFields.Add(f);
                SaveFormatText = $"RGSS · {doc.Raw.Length:N0} 字节 · {doc.Encoding.WebName} · {(doc.Complete ? "解析完整" : "尾部不完整，不建议修改")} · {fields.Count} 项";
            }
            else
            {
                var engine = game?.EngineId ?? RpgMakerSave.DetectEngine(item.Path);
                var names = game is null ? null : await Task.Run(() => GameDataNames.Load(game.RootDir, engine));
                var doc = await Task.Run(() => RpgMakerSave.Load(item.Path, engine));
                _jsonSave = doc;
                var fields = RpgMakerSaveScanner.Scan(doc, names, ShowAllSaveFields);
                foreach (var f in fields) SaveFields.Add(f);
                SaveFormatText = $"{(engine == "mv" ? "MV（LZString）" : "MZ（JSON）")} · {doc.JsonText.Length:N0} 字符 · {fields.Count} 项";
            }
            SaveHint = "只改你填了「新值」的项，其余字节不动。";
            ApplySaveFieldFilter();
        }
        catch (Exception ex)
        {
            SaveHint = "读取存档失败：" + ex.Message;
            SaveFormatText = "";
        }
    }

    private void FillSaveGold()
    {
        var n = SaveQuickActions.FillGold(SaveFields);
        StatusText = n == 0 ? "没找到金钱字段" : $"已把 {n} 个金钱字段填为 {SaveQuickActions.MaxGold}，点「备份并写入」生效";
        ApplySaveFieldFilter();
    }

    private void FillSaveLevels()
    {
        var n = SaveQuickActions.FillLevels(SaveFields);
        StatusText = n == 0 ? "没找到等级字段" : $"已把 {n} 个等级字段填为 {SaveQuickActions.MaxLevel}，点「备份并写入」生效";
        ApplySaveFieldFilter();
    }

    private void FillSaveItems()
    {
        var n = SaveQuickActions.FillItemCounts(SaveFields);
        StatusText = n == 0 ? "没有已持有的道具/武器/防具" : $"已把 {n} 个道具数量填为 {SaveQuickActions.DefaultItemCount}，点「备份并写入」生效";
        ApplySaveFieldFilter();
    }

    private async Task RestoreSelectedSaveBackupAsync()
    {
        if (SelectedSaveBackup is null) { Ui.Info("先选一份备份。"); return; }
        var target = SelectedSaveBackup.OriginalPath;
        if (!Ui.Confirm($"还原到 {SelectedSaveBackup.CreatedText} 的备份？\n{target}")) return;
        var (ok, msg) = SaveBackup.Restore(SelectedSaveBackup);
        if (ok)
        {
            Ui.Info(msg);
            await LoadSaveFieldsAsync(SelectedSaveFile);
        }
        else Ui.Error(msg);
    }

    private void CleanupSaveBackups()
    {
        if (SelectedGame is null) return;
        if (!Ui.Confirm($"只保留最近 10 份存档备份，更早的会删除。\n当前 {SaveEditBackups.Count} 份，继续？")) return;
        var (deleted, msg) = SaveBackup.Cleanup(SelectedGame.Id, 10);
        SaveEditBackups.Clear();
        foreach (var b in SaveBackup.List(SelectedGame.Id)) SaveEditBackups.Add(b);
        StatusText = msg;
        Ui.Info(msg);
    }
    private async Task ApplySaveAsync()
    {
        if (SelectedGame is null || SelectedSaveFile is null) return;
        var changed = SaveFields.Where(f => f.Changed).ToList();
        if (changed.Count == 0) { Ui.Info("没有改动任何值。"); return; }
        if (!Ui.Confirm($"要修改 {changed.Count} 个值并写入：\n{SelectedSaveFile.Name}\n\n写入前会自动备份，出问题可以还原。")) return;

        using var applySaveBusy = AcquireBusy("写入存档");
        BusyText = "写入存档…";
        try
        {
            var path = SelectedSaveFile.Path;
            var backup = SaveBackup.Create(path, SelectedGame.Id, "修改器");
            int n; List<string> errors;
            if (_rgssSave != null)
            {
                (n, errors) = _rgssSave.ApplyEdits(changed);
                if (n > 0) _rgssSave.SaveTo(path);
            }
            else if (_jsonSave != null)
            {
                (n, errors) = _jsonSave.ApplyEdits(changed);
                if (n > 0) _jsonSave.SaveTo(path);
            }
            else return;

            StatusText = n > 0 ? $"已写入 {n} 个值（备份：{backup.Id}）" : "没有写入";
            if (errors.Count > 0) Ui.Info("部分失败：\n" + string.Join("\n", errors.Take(8)));
            else Ui.Info($"已写入 {n} 个值。\n备份：{backup.BackupPath}\n\n进游戏前建议先备份一份存档目录。");
            await LoadSaveFieldsAsync(SelectedSaveFile);
        }
        catch (Exception ex)
        {
            Log.Error(ex.ToString());
            Ui.Error("写入失败：" + ex.Message);
        }
    }

    private async Task RestoreSaveAsync()
    {
        if (SelectedSaveFile is null || SelectedGame is null) return;
        var backup = SaveBackup.List(SelectedGame.Id)
            .FirstOrDefault(b => b.OriginalPath.Equals(SelectedSaveFile.Path, StringComparison.OrdinalIgnoreCase));
        if (backup is null) { Ui.Info("这个存档还没有备份。"); return; }
        if (!Ui.Confirm($"还原到 {backup.CreatedText} 的备份？\n{SelectedSaveFile.Name}")) return;
        var (ok, msg) = SaveBackup.Restore(backup, SelectedSaveFile.Path);
        if (ok) { Ui.Info(msg); await LoadSaveFieldsAsync(SelectedSaveFile); }
        else Ui.Error(msg);
    }

    private async Task PickSaveDirAsync()
    {
        var dir = Ui.PickFolder("选择存档文件夹（里面的存档会列出来）");
        if (string.IsNullOrWhiteSpace(dir)) return;
        if (!_manualSaveDirs.Contains(dir, StringComparer.OrdinalIgnoreCase)) _manualSaveDirs.Add(dir);
        await Task.CompletedTask;
        var game = SelectedGame;
        if (game is null) return;
        foreach (var ext in SaveLocator.Extensions)
        {
            foreach (var f in Directory.EnumerateFiles(dir, ext, SearchOption.TopDirectoryOnly))
            {
                if (SaveFiles.Any(i => i.Path.Equals(f, StringComparison.OrdinalIgnoreCase))) continue;
                var info = new FileInfo(f);
                SaveFiles.Add(new SaveFileItem { Name = info.Name, Path = info.FullName, Size = info.Length, Modified = info.LastWriteTime });
            }
        }
        SaveHint = $"已加入 {SaveFiles.Count} 个存档。";
    }

    // ───────────── 修改器：作弊插件 ─────────────

    private bool _cheatGod;
    private bool _cheatNoclip;
    private bool _cheatNoEncounter;
    private bool _cheatAlwaysDash;
    private int _cheatSpeedIndex;
    private string _cheatStatus = "选中 MV/MZ、XP/VX/VX Ace 游戏后可安装作弊插件。";

    public bool CheatGod { get => _cheatGod; set { _cheatGod = value; OnPropertyChanged(); } }
    public bool CheatNoclip { get => _cheatNoclip; set { _cheatNoclip = value; OnPropertyChanged(); } }
    public bool CheatNoEncounter { get => _cheatNoEncounter; set { _cheatNoEncounter = value; OnPropertyChanged(); } }
    public bool CheatAlwaysDash { get => _cheatAlwaysDash; set { _cheatAlwaysDash = value; OnPropertyChanged(); } }
    public int CheatSpeedIndex { get => _cheatSpeedIndex; set { _cheatSpeedIndex = value; OnPropertyChanged(); } }

    public string CheatStatus
    {
        get => _cheatStatus;
        set { _cheatStatus = value; OnPropertyChanged(); }
    }

    public string[] CheatSpeedOptions { get; } = { "原速", "×2", "×3" };
    public string[] CheatHotkeyOptions => MvMzCheats.HotkeyOptions;
    public bool CheatPanel
    {
        get => Settings.CheatPanel;
        set { Settings.CheatPanel = value; OnPropertyChanged(); SaveSettingsDebounced(); }
    }
    public string CheatHotkey
    {
        get => Settings.CheatHotkey;
        set
        {
            Settings.CheatHotkey = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HostOverlayHotkeyMessage));
            SaveSettingsDebounced();
        }
    }
    private bool _showAllSaveFields;
    public bool ShowAllSaveFields
    {
        get => _showAllSaveFields;
        set { _showAllSaveFields = value; OnPropertyChanged(); _ = LoadSaveFieldsAsync(SelectedSaveFile); }
    }

    private CheatOptions BuildCheatOptions() => new()
    {
        GodMode = CheatGod,
        Noclip = CheatNoclip,
        NoEncounter = CheatNoEncounter,
        AlwaysDash = CheatAlwaysDash,
        SpeedMultiplier = CheatSpeedIndex switch { 1 => 2.0, 2 => 3.0, _ => 1.0 },
        InGamePanel = CheatPanel,
        Hotkey = CheatHotkey
    };

    public void RefreshCheatStatus()
    {
        if (SelectedGame is null) { CheatStatus = "选中 MV/MZ、XP/VX/VX Ace 游戏后可安装作弊插件。"; return; }
        if (RgssCheats.Supports(SelectedGame))
        {
            CheatStatus = RgssCheats.IsInstalled(SelectedGame)
                ? "已安装 RGSS 脚本（F8 面板；改选项后点「安装/更新」）"
                : $"未安装（{SelectedGame.EngineName}：通过扩展脚本生效，可一键卸载）";
            return;
        }
        if (SelectedGame.EngineId is not ("mv" or "mz"))
        {
            CheatStatus = $"{SelectedGame.EngineName} 不支持作弊插件（支持 MV/MZ、XP/VX/VX Ace）。";
            return;
        }
        CheatStatus = MvMzCheats.IsInstalled(SelectedGame)
            ? $"已安装（热键 {Settings.CheatHotkey}；改选项后点「安装/更新」）"
            : "未安装";
    }

    private async Task ApplyCheatAsync()
    {
        if (SelectedGame is null) return;
        if (SelectedGame.EngineId is not ("mv" or "mz") && !RgssCheats.Supports(SelectedGame))
        {
            Ui.Info("作弊插件只支持 MV/MZ、XP/VX/VX Ace。");
            return;
        }
        var options = BuildCheatOptions();
        if (!options.Any) { Ui.Info("至少勾选一项。"); return; }

        if (RgssCheats.Supports(SelectedGame))
        {
            if (!Ui.Confirm($"给《{SelectedGame.Title}》安装 RGSS 作弊脚本：{options.Summary()}\n\n" +
                            "· 不改原脚本：生成 Data\\Scripts.gtbox.rvdata2 并让 Game.ini 指向它\n" +
                            "· 游戏里按 F8 呼出面板，可一键卸载还原\n· 只对单机游戏有效")) return;
            using var rgssCheatBusy = AcquireBusy("安装RGSS作弊脚本");
            BusyText = "安装 RGSS 脚本…";
            try
            {
                var (ok, msg) = await Task.Run(() => RgssCheats.Install(SelectedGame, options));
                if (ok) { Ui.Info(msg); StatusText = msg; } else { Ui.Error(msg); StatusText = msg; }
                RefreshCheatStatus();
            }
            catch { throw; }
            return;
        }

        if (!Ui.Confirm($"给《{SelectedGame.Title}》安装/更新作弊插件：{options.Summary()}\n\n" +
                        "· 只往 js/plugins 放一个插件，可一键卸载\n" +
                        "· 只对单机游戏有效，请勿用于联机/竞技\n· 会改动游戏体验，注意存档")) return;
        using var mvMzCheatBusy = AcquireBusy("安装作弊插件");
        BusyText = "安装作弊插件…";
        try
        {
            var (ok, msg) = await Task.Run(() => MvMzCheats.Install(SelectedGame, options));
            if (ok) { Ui.Info(msg); StatusText = msg; } else { Ui.Error(msg); StatusText = msg; }
            RefreshCheatStatus();
        }
        catch { throw; }
    }

    private async Task RemoveCheatAsync()
    {
        if (SelectedGame is null) return;
        if (RgssCheats.Supports(SelectedGame))
        {
            if (!Ui.Confirm("卸载 RGSS 作弊脚本并还原 Game.ini？")) return;
            using var rgssCheatRemoveBusy = AcquireBusy("卸载RGSS作弊脚本");
            try
            {
                var (ok, msg) = await Task.Run(() => RgssCheats.Uninstall(SelectedGame));
                if (ok) Ui.Info(msg); else Ui.Error(msg);
                StatusText = msg;
                RefreshCheatStatus();
            }
            catch { throw; }
            return;
        }
        if (!Ui.Confirm("卸载作弊插件并还原 plugins.js？")) return;
        using var mvMzCheatRemoveBusy = AcquireBusy("卸载作弊插件");
        try
        {
            var (ok, msg) = await Task.Run(() => MvMzCheats.Uninstall(SelectedGame));
            if (ok) Ui.Info(msg); else Ui.Error(msg);
            StatusText = msg;
            RefreshCheatStatus();
        }
        catch { throw; }
    }

    // ───────────── 过滤 / 统计 ─────────────

    public string[] FilterOptions { get; } = { "全部", "待翻译", "已翻译", "失败", "已跳过" };

    private void ApplyFilter()
    {
        Segments.Clear();
        if (Project is null) { RefreshStats(); return; }
        IEnumerable<Segment> q = Project.Segments;
        q = FilterIndex switch
        {
            1 => q.Where(s => !s.Excluded && !s.HasTranslation),
            2 => q.Where(s => s.HasTranslation),
            3 => q.Where(s => s.Failed),
            4 => q.Where(s => s.Excluded),
            _ => q
        };
        if (LangFilterIndex != 0)
            q = q.Where(PassLanguage);
        if (!string.IsNullOrWhiteSpace(SearchText))
            q = q.Where(s => s.Original.Contains(SearchText, StringComparison.OrdinalIgnoreCase) ||
                             s.Translated.Contains(SearchText, StringComparison.OrdinalIgnoreCase));
        int limit = 3000;
        foreach (var s in q.Take(limit)) Segments.Add(s);
        // 列表截断只影响显示，不该覆盖调用方刚刚写入的“翻译完成/已停止/预算中止”等状态文案。
        if (q.Count() > limit) Log.Info($"列表只显示前 {limit} 条（当前筛选共 {q.Count()} 条）；请用搜索缩小范围");
        RefreshLanguageHistogram();
        RefreshStats();
    }

    private void RefreshStats()
    {
        OnPropertyChanged(nameof(StatsText));
        OnPropertyChanged(nameof(CacheStats));
        // F-18：TM 命中/已存计数也会在翻译、剪贴板/OCR、资产包导入、补丁回填后变化；
        // 统一在统计刷新时通知，避免 TmStatusText 只在开关/导入时更新而滞后。
        OnPropertyChanged(nameof(TmStatusText));
        RefreshPipeline();
    }

    private void StatsTextRefresh() => OnPropertyChanged(nameof(StatsText));

    private void RefreshCommands()
    {
        // 每次反射收集全部命令（不缓存：构造期部分属性还没赋值，缓存会漏掉命令）。
        // 历史上是手写列表，新增 ApplyCheatCommand 后忘了加进去，按钮一直是灰的。
        foreach (var c in GetType().GetProperties()
                     .Select(p => p.GetValue(this))
                     .Where(v => v is RelayCommand or AsyncRelayCommand))
        {
            switch (c)
            {
                case RelayCommand rc: rc.RaiseCanExecuteChanged(); break;
                case AsyncRelayCommand ac: ac.RaiseCanExecuteChanged(); break;
            }
        }
    }

    private void OnLog(string line)
    {
        var app = System.Windows.Application.Current;
        if (app is null)
        {
            // 没有 WPF 应用（自测 / 命令行）时直接更新，方便断言
            LogLines.Add(line);
            LastLogLine = line;
            while (LogLines.Count > 300) LogLines.RemoveAt(0);
            LogText = string.Join(Environment.NewLine, LogLines.TakeLast(60));
            return;
        }
        app.Dispatcher.BeginInvoke(new Action(() =>
        {
            LogLines.Add(line);
            LastLogLine = line;
            while (LogLines.Count > 300) LogLines.RemoveAt(0);
            LogText = string.Join(Environment.NewLine, LogLines.TakeLast(60));
        }));
    }

    /// <summary>F-23：VM 关闭前通知 UI 层取消在途剪贴板/OCR/重译操作（Shell 订阅后禁止新操作并取消当前操作 CTS）。</summary>
    public event Action? ClipboardOperationShutdownRequested;

    public void OnClosing()
    {
        _timer.Stop();
        _settingsSaveTimer?.Stop();
        // F-23：先取消在途剪贴板/OCR/重译，再有界等待底层翻译任务退出（≤2s，不无限等待、不强杀）。
        // 剪贴板/OCR 文本翻译都经过 _clipboardTranslateGate；Wait 成功说明底层翻译已释放闸门，归还计数保持闸门可用。
        // 截图/OCR 识别等 UI 续体不在此阻塞等待：Shell 已递增代际并关闭窗口，续体恢复后会因 IsCurrentRequest/IsAlive 失效或窗口已关而不写 UI。
        try { ClipboardOperationShutdownRequested?.Invoke(); }
        catch (Exception ex) { Log.Warn("关闭前取消剪贴板/OCR 操作异常：" + ex.Message); }
        try
        {
            if (_clipboardTranslateGate.Wait(2000))
                _clipboardTranslateGate.Release();
            else
                Log.Warn("关闭前等待剪贴板/OCR 翻译结束超时（2000ms），已安全 detach：后续结果不再写入窗口或 UI。");
        }
        catch (Exception ex) { Log.Warn("关闭前等待剪贴板/OCR 翻译异常：" + ex.Message); }
        // H5/F-21：关闭前有界等待暂停落盘任务，避免进程退出截断“已保存”的暂停结果（正在运行的翻译由 F-23 生命周期处理）。
        try
        {
            var pauseSave = TranslationPauseSaveTask;
            if (pauseSave is not null && !pauseSave.IsCompleted) pauseSave.Wait(3000);
        }
        catch (Exception ex) { Log.Warn("关闭前等待暂停保存任务异常：" + ex.Message); }
        try { _projectLoadVersion++; _projectLoadCts?.Cancel(); _projectLoadCts?.Dispose(); _projectLoadCts = null; } catch { }
        _projectLoadBusyLease?.Dispose();
        _projectLoadBusyLease = null;
        CancelUpdateWork();
        _isProjectLoading = false;
        ProjectSaveQueue.ConflictDetected -= OnProjectSaveConflict;
        Log.Message -= OnLog;
        SaveSettings();
    }

    private static string SafeName(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "game" : name;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
