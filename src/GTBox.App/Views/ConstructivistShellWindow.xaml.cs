using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GTBox.Core.Models;
using GTBox.Core.NativeMemory;
using GTBox.Core.Storage;
using GTBox.Core.Launching;

namespace GTBox.App.Views;

/// <summary>新前端 Shell（从零按 DrawAI 02 画板搭建；不复用旧 MainWindow.xaml 视觉树）。</summary>
public partial class ConstructivistShellWindow : Window, IUiService, System.ComponentModel.INotifyPropertyChanged
{
    private readonly MainViewModel _vm;
    private int _libraryFilter; // 0 全部 / 1 已译完 / 2 翻译中 / 3 未翻译 / 4 不可运行
    private int _translateFilter; // 0 全部 / 1 待翻译 / 2 已翻译 / 3 失败
    private sealed record ProjectCardStats(int Total, int Done, long Stamp);
    private readonly Dictionary<string, ProjectCardStats> _projectStats = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, LibraryCard> _libraryCardCache = new(StringComparer.OrdinalIgnoreCase);
    private bool _libraryRefreshQueued;
    private bool _syncingLibrarySelection;
    private bool _translateRefreshQueued;
    private bool _statsWorkerRunning;
    private readonly DispatcherTimer _translateSearchDebounce = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private readonly DispatcherTimer _editSaveDebounce = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private TranslationProject? _pendingEditProject;
    private readonly LibraryTagStore _tagStore = new();
    private string? _tagFilterId;
    private string _tagFilterSignature = "";
    private GameEntry? _tagEditorGame;
    private string? _editingTagId;
    private string _editingTagColor = "#C8251C";
    private string _newTagColorHex = LibraryTagStore.DefaultColor;
    private const int MaxVisibleCardTags = 6;
    private static readonly (string Label, string Hex)[] TagColorPalette =
    {
        ("红", "#C8251C"), ("橙", "#D97706"), ("绿", "#2F6B45"),
        ("蓝", "#2563EB"), ("紫", "#7C3AED"), ("灰", "#6B7280")
    };
    public ObservableCollection<Segment> TranslateRows { get; } = new();
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    public string PendingText => Math.Max(0, (_vm.Project?.Total ?? 0) - (_vm.Project?.DoneCount ?? 0)).ToString("N0");
    public string FailedText => _vm.Segments.Count(s => s.Failed).ToString("N0");

    public sealed class LibraryCard : System.ComponentModel.INotifyPropertyChanged
    {
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        public void NotifyCoverChanged() => PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(CoverPath)));
        public GameEntry Game { get; init; } = null!;
        /// <summary>收藏状态实时读取 Game.Favorite（唯一数据源）；切换后由 NotifyFavoriteChanged 通知界面刷新。</summary>
        public bool IsFavorite => Game.Favorite;
        public string FavoriteGlyph => IsFavorite ? "★" : "☆";
        public string FavoriteLabel => IsFavorite ? "已收藏" : "收藏";
        public string FavoriteToolTip => IsFavorite ? "已收藏，排在游戏库最前；点击取消收藏" : "收藏此游戏，收藏后优先排在最前";
        public string FavoriteAutomationName => IsFavorite ? "取消收藏" : "收藏";
        public void NotifyFavoriteChanged()
        {
            foreach (var name in new[] { nameof(IsFavorite), nameof(FavoriteGlyph), nameof(FavoriteLabel), nameof(FavoriteToolTip), nameof(FavoriteAutomationName) })
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));
        }
        /// <summary>隐藏状态实时读取 Game.Hidden（唯一数据源）；切换后由 NotifyHiddenChanged 通知界面刷新。</summary>
        public bool IsHidden => Game.Hidden;
        public string HideLabel => IsHidden ? "取消隐藏" : "隐藏";
        public string HideToolTip => IsHidden ? "取消隐藏，让此游戏重新显示在游戏库中" : "隐藏此游戏：只隐藏卡片，不删除库记录、游戏文件或翻译项目；可开启「显示已隐藏」找回";
        public string HideAutomationName => IsHidden ? "取消隐藏" : "隐藏";
        public Visibility HiddenBadgeVisibility => IsHidden ? Visibility.Visible : Visibility.Collapsed;
        public void NotifyHiddenChanged()
        {
            foreach (var name in new[] { nameof(IsHidden), nameof(HideLabel), nameof(HideToolTip), nameof(HideAutomationName), nameof(HiddenBadgeVisibility) })
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));
        }
        public string Title => Game.DisplayTitle;
        public string EngineName => Game.EngineName;
        public string CoverPath => Game.CoverPath;
        public string Meta { get; init; } = "";
        public string StatusText { get; init; } = "";
        public Brush StatusBrush { get; init; } = Brushes.Gray;
        public double Progress { get; init; }
        public IReadOnlyList<CardTag> Tags { get; init; } = Array.Empty<CardTag>();
        public bool HasTags => Tags.Count > 0;
        public string ActionLabel { get; init; } = "";
        public bool IsRunAction { get; init; }
        public bool CanInjectRun => Game.Exists && GTBox.Core.Runtime.RuntimeHostPlanner.Plan(Game).Supported;
        public Brush ActionBackground => IsRunAction ? new SolidColorBrush(Color.FromRgb(0xC8, 0x25, 0x1C)) : new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F));
        public Brush ActionForeground => IsRunAction ? Brushes.White : new SolidColorBrush(Color.FromRgb(0xF5, 0xEE, 0xE0));
    }

    /// <summary>卡片上的只读标签徽标；十六进制色参与缓存比较，Brush 只负责绘制。</summary>
    public sealed record CardTag(string Name, string BackgroundHex, string ForegroundHex)
    {
        public Brush Background { get; } = FrozenBrush(BackgroundHex);
        public Brush Foreground { get; } = FrozenBrush(ForegroundHex);

        private static Brush FrozenBrush(string hex)
        {
            var brush = new SolidColorBrush(Color.FromRgb(
                Convert.ToByte(hex.Substring(1, 2), 16),
                Convert.ToByte(hex.Substring(3, 2), 16),
                Convert.ToByte(hex.Substring(5, 2), 16)));
            brush.Freeze();
            return brush;
        }
    }

    public ObservableCollection<LibraryCard> LibraryCards { get; } = new();

    public sealed class ShellNavItem
    {
        public string Number { get; init; } = "";
        public string Title { get; init; } = "";
        public int PageIndex { get; init; }
    }

    public List<ShellNavItem> DesignNavItems { get; } = new()
    {
        new() { Number = "01", Title = "游戏库", PageIndex = 0 },
        new() { Number = "02", Title = "翻译中心", PageIndex = 1 },
        new() { Number = "03", Title = "术语表", PageIndex = 2 },
        new() { Number = "04", Title = "工具箱", PageIndex = 3 },
        new() { Number = "05", Title = "设置", PageIndex = 4 },
        new() { Number = "06", Title = "更新与关于", PageIndex = 5 },
    };

    public ConstructivistShellWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel(this, loadProjectsInBackground: true);
        _tagStore.Load();
        _vm.CoverChanged += OnCoverChanged;
        _vm.ProofreadDataChanged += OnProofreadDataChanged;
        InitClipboardHotkey();
        DataContext = _vm;
        _editSaveDebounce.Tick += (_, _) => FlushPendingProjectSave();
        CoverConverter.CoverReady += OnCoverReady;
        Closed += (_, _) =>
        {
            _vm.CoverChanged -= OnCoverChanged;
            _vm.ProofreadDataChanged -= OnProofreadDataChanged;
            DisposeClipboardHotkey();
            CoverConverter.CoverReady -= OnCoverReady;
            FlushPendingProjectSave();
            try { ProjectSaveQueue.FlushAllAsync().GetAwaiter().GetResult(); } catch { }
            try { _vm.OnClosing(); } catch { }
        };
        PreviewKeyDown += OnGlobalKeyDown;
        Loaded += (_, _) =>
        {
            // Round106：旧工程首次确认迁移必须先于 LastGameId 恢复/首次 LoadProject（RestoreLast 在 ApplicationIdle）。
            _vm.CheckLegacyMigrationOnFirstLoad();
            if (_vm.HasStorageWarning && !string.IsNullOrWhiteSpace(_vm.StorageWarning))
                ThemedDialog.Error(this, _vm.StorageWarning, "数据文件警告");
            UpdateGlossaryActionButtons();
        };
        _translateSearchDebounce.Tick += (_, _) => { _translateSearchDebounce.Stop(); RefreshTranslateRows(); };
        _vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.SearchText)) ScheduleLibraryRefresh(); };
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.PageIndex) && _vm.PageIndex != 0)
                CloseTagEditor();
            if (e.PropertyName == nameof(MainViewModel.PageIndex) && _vm.PageIndex == 5)
                RefreshRestoreBackupState();
            if (e.PropertyName == nameof(MainViewModel.PageIndex) && _vm.PageIndex == 1 && _vm.SelectedGame is null && _vm.FilteredGames.Count > 0)
            {
                _vm.SelectedGame = _vm.FilteredGames[0];
                return;
            }
            if (e.PropertyName == nameof(MainViewModel.PageIndex) && _vm.PageIndex == 0)
                Dispatcher.BeginInvoke(new Action(SyncLibrarySelection), DispatcherPriority.Loaded);
            if (e.PropertyName is nameof(MainViewModel.Project) or nameof(MainViewModel.SelectedGame))
            {
                if (e.PropertyName == nameof(MainViewModel.SelectedGame))
                {
                    FlushPendingProjectSave();
                    SyncLibrarySelection();
                }
                UpdateTranslateMetrics();
                RefreshTranslateRows();
            }
        };
        _vm.FilteredGames.CollectionChanged += (_, _) => ScheduleLibraryRefresh();
        _vm.Segments.CollectionChanged += (_, _) => ScheduleTranslateRefresh();
        LoadProjectStatsCache();
        UpdateNewTagColorSelection();
        RefreshTagFilters();
        RefreshLibraryCards();
        RefreshTranslateRows();
        UpdateTranslateMetrics();
        RefreshRestoreBackupState();
        if (int.TryParse(Environment.GetEnvironmentVariable("GTBOX_NEWFRONT_PAGE"), out var startPage))
            _vm.PageIndex = Math.Clamp(startPage, 0, 5);
        if (int.TryParse(Environment.GetEnvironmentVariable("GTBOX_NEWFRONT_SETTINGS_SECTION"), out var settingsSection))
            _vm.SettingsSectionIndex = Math.Clamp(settingsSection, 0, 4);
        var globalGlossary = string.Equals(Environment.GetEnvironmentVariable("GTBOX_NEWFRONT_GLOSSARY_TAB"), "global", StringComparison.OrdinalIgnoreCase);
        if (globalGlossary)
            _vm.IsGlobalTab = true;
        ApplyGlossaryTabVisuals(globalGlossary ? 1 : 0);
        if (int.TryParse(Environment.GetEnvironmentVariable("GTBOX_NEWFRONT_TOOLBOX_TAB"), out var toolboxTab))
            ApplyToolboxTab(Math.Clamp(toolboxTab, 0, 5));
        var autoScan = Environment.GetEnvironmentVariable("GTBOX_LIBRARY_AUTOSCAN");
        if (!string.IsNullOrWhiteSpace(autoScan))
        {
            // 仅自动化验收用：启动后自动触发一次扫描；正常启动不设置该环境变量。
            Loaded += async (_, _) =>
            {
                try
                {
                    if (int.TryParse(Environment.GetEnvironmentVariable("GTBOX_LIBRARY_AUTOSCAN_DELAY_MS"), out var delay) && delay > 0)
                        await Task.Delay(delay);
                    await _vm.AddFolderByPathAsync(autoScan);
                }
                catch { }
            };
        }
    }

    private void OnCoverChanged(GameEntry game)
    {
        if (Dispatcher is null) return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            foreach (var card in LibraryCards.ToList())
            {
                if (string.Equals(card.Game.Id, game.Id, StringComparison.OrdinalIgnoreCase))
                    card.NotifyCoverChanged();
            }
        }));
    }

    private void OnCoverReady(string path)
    {
        // 事件在工作线程触发：只做 Dispatcher 投递，实际重新求值/更新绑定在 UI 线程。
        try
        {
            _ = Dispatcher.BeginInvoke(new Action(() =>
            {
                foreach (var card in LibraryCards.ToList())
                    if (string.Equals(card.CoverPath, path, StringComparison.OrdinalIgnoreCase)) card.NotifyCoverChanged();
            }), DispatcherPriority.Background);
        }
        catch { }
    }

    private void OnGlobalKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && TagEditorOverlay.Visibility == Visibility.Visible)
        {
            e.Handled = true;
            CloseTagEditor();
            return;
        }
        if (e.Key == Key.Escape && QueueMapPanel is { Visibility: Visibility.Visible })
        {
            e.Handled = true;
            QueueMapPanel.Visibility = Visibility.Collapsed;
            return;
        }
        if (e.Key == Key.Escape && ProofreadPanel is { Visibility: Visibility.Visible })
        {
            e.Handled = true;
            ProofreadPanel.Visibility = Visibility.Collapsed;
            return;
        }
        if (e.Key == Key.K && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            e.Handled = true;
            OpenCommandPalette();
        }
    }

    private void OnOpenCommandPaletteClick(object sender, RoutedEventArgs e) => OpenCommandPalette();

    /// <summary>把一次批量重建中的大量 CollectionChanged 合并成一次 UI 刷新，避免 O(N²) 卡顿。</summary>
    private void ScheduleLibraryRefresh()
    {
        if (_libraryRefreshQueued) return;
        _libraryRefreshQueued = true;
        Dispatcher.BeginInvoke(new Action(() => { _libraryRefreshQueued = false; RefreshLibraryCards(); }), DispatcherPriority.Background);
    }

    private void ScheduleTranslateRefresh()
    {
        if (_translateRefreshQueued) return;
        _translateRefreshQueued = true;
        Dispatcher.BeginInvoke(new Action(() => { _translateRefreshQueued = false; RefreshTranslateRows(); }), DispatcherPriority.Background);
    }

    private void OpenCommandPalette() => new CommandPalette(_vm) { Owner = this }.ShowDialog();

    private void RefreshLibraryCards()
    {
        try
        {
            var wanted = new List<LibraryCard>();
            foreach (var g in _vm.FilteredGames.ToList())
            {
                var stats = TryGetProjectStats(g.Id);
                var known = stats is not null;
                var total = stats?.Total ?? 0;
                var done = stats?.Done ?? 0;
                var pct = total > 0 ? Math.Round(done * 100.0 / total, 1) : 0;
                var runnable = g.Exists;
                var translated = total > 0 && done > 0;
                var bucket = !runnable ? 4 : (total > 0 && done >= total ? 1 : (translated ? 2 : 3));
                if (_libraryFilter != 0 && bucket != _libraryFilter) continue;
                if (_tagFilterId is not null && !GameHasTag(g, _tagFilterId)) continue;
                var meta = !known ? "正在读取项目统计…" : (total > 0 ? $"{total:N0} 条 · 已译 {pct:0.#}%" : "尚未提取 · 可扫描");
                var status = !runnable ? "不可运行" : (translated ? "可运行" : "待翻译");
                var brush = !runnable || !translated ? new SolidColorBrush(Color.FromRgb(0xC8, 0x25, 0x1C)) : new SolidColorBrush(Color.FromRgb(0x35, 0x58, 0x3F));
                var tags = BuildCardTags(g);
                if (_libraryCardCache.TryGetValue(g.Id, out var old) && ReferenceEquals(old.Game, g) && old.Meta == meta && old.StatusText == status && old.Progress == pct && old.Game.Exists == runnable
                    && old.Game.RunInJapanese == g.RunInJapanese && old.Tags.SequenceEqual(tags) && old.Game.Favorite == g.Favorite && old.Game.Hidden == g.Hidden)
                    wanted.Add(old);
                else
                {
                    var fresh = new LibraryCard
                    {
                        Game = g, Meta = meta, StatusText = status, StatusBrush = brush, Progress = pct,
                        Tags = tags,
                        ActionLabel = translated && runnable ? "注入运行" : "开始翻译",
                        IsRunAction = translated && runnable
                    };
                    _libraryCardCache[g.Id] = fresh;
                    wanted.Add(fresh);
                }
            }
            // 保留已有卡片对象与封面，只做最小增删/移动；避免搜索时每按一键重建全部卡片和图片。
            for (var i = 0; i < wanted.Count; i++)
            {
                if (i < LibraryCards.Count && ReferenceEquals(LibraryCards[i], wanted[i])) continue;
                var existingIndex = -1;
                for (var j = i + 1; j < LibraryCards.Count; j++)
                    if (ReferenceEquals(LibraryCards[j], wanted[i])) { existingIndex = j; break; }
                if (existingIndex >= 0) LibraryCards.Move(existingIndex, i);
                else LibraryCards.Insert(i, wanted[i]);
            }
            while (LibraryCards.Count > wanted.Count) LibraryCards.RemoveAt(LibraryCards.Count - 1);
            if (ChipAllText is not null)
            {
                var runnable = 0; var completed = 0; var untranslated = 0; var translatedTotal = 0; var statsKnown = 0;
                foreach (var g in _vm.Games)
                {
                    if (g.Exists) runnable++;
                    var st = TryGetProjectStats(g.Id);
                    if (st is null) continue;
                    statsKnown++;
                    translatedTotal += st.Done;
                    if (st.Total > 0 && st.Done >= st.Total) completed++;
                    if (g.Exists && st.Done == 0) untranslated++;
                }
                ChipAllText.Text = $"全部 {_vm.Games.Count}";
                ChipDoneText.Text = $"已译完 {completed}";
                ChipUntranslatedText.Text = $"未翻译 {untranslated}";
                ChipBrokenText.Text = $"不可运行 {_vm.Games.Count - runnable}";
                if (LibraryCompletedText is not null) LibraryCompletedText.Text = statsKnown == _vm.Games.Count ? completed.ToString() : "…";
                if (LibraryTranslatedText is not null) LibraryTranslatedText.Text = statsKnown == _vm.Games.Count ? translatedTotal.ToString("N0") : "…";
            }
            if (LibraryEmptyState is not null)
                LibraryEmptyState.Visibility = wanted.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            RefreshTagFilters();
            SyncLibrarySelection();
        }
        catch { }
    }

    /// <summary>Round101：让 LibraryListBox 的选中项始终跟随 VM.SelectedGame（程序改选/从翻译中心返回/筛选或删除后同步；防重入）。</summary>
    private void SyncLibrarySelection()
    {
        if (LibraryListBox is null) return;
        var selectedId = _vm.SelectedGame?.Id;
        LibraryCard? target = selectedId is null
            ? null
            : LibraryCards.FirstOrDefault(c => string.Equals(c.Game.Id, selectedId, StringComparison.OrdinalIgnoreCase));
        var current = LibraryListBox.SelectedItem as LibraryCard;
        if (ReferenceEquals(current, target)) return;
        _syncingLibrarySelection = true;
        try
        {
            LibraryListBox.SelectedItem = target;
            if (target is not null) LibraryListBox.ScrollIntoView(target);
        }
        catch { }
        finally { _syncingLibrarySelection = false; }
    }

    private ProjectCardStats? TryGetProjectStats(string gameId)
    {
        long stamp = 0;
        try
        {
            var path = ProjectStore.PathFor(gameId);
            if (File.Exists(path)) stamp = File.GetLastWriteTimeUtc(path).Ticks;
        }
        catch { }
        if (_projectStats.TryGetValue(gameId, out var hit) && hit.Stamp == stamp) return hit;
        // 项目 JSON 很大（部分数万条）：绝不在 UI 线程同步解析；单个后台工作线程顺序读取，全部完成后只刷新一次卡片。
        StartProjectStatsWorker();
        return null;
    }

    private void StartProjectStatsWorker()
    {
        if (_statsWorkerRunning) return;
        _statsWorkerRunning = true;
        var ids = _vm.Games.Select(g => g.Id).ToList();
        var snapshot = _projectStats.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
        _ = Task.Run(() =>
        {
            var results = new List<(string Id, ProjectCardStats Stats)>();
            foreach (var id in ids)
            {
                long stamp = 0;
                try { var path = ProjectStore.PathFor(id); if (File.Exists(path)) stamp = File.GetLastWriteTimeUtc(path).Ticks; } catch { }
                if (snapshot.TryGetValue(id, out var cached) && cached.Stamp == stamp)
                {
                    results.Add((id, cached));
                    continue;
                }
                var total = 0; var done = 0;
                try { var p = ProjectStore.Load(id); if (p is not null) { total = p.Total; done = p.DoneCount; } } catch { }
                results.Add((id, new ProjectCardStats(total, done, stamp)));
            }
            Dispatcher.BeginInvoke(new Action(() =>
            {
                foreach (var r in results) _projectStats[r.Id] = r.Stats;
                _statsWorkerRunning = false;
                SaveProjectStatsCache();
                ScheduleLibraryRefresh();
            }), DispatcherPriority.Background);
        });
    }

    private static string ProjectStatsCachePath => Path.Combine(GTBox.Core.AppPaths.DataDir, "project-stats-cache.json");

    private void LoadProjectStatsCache()
    {
        try
        {
            if (!File.Exists(ProjectStatsCachePath)) return;
            var map = JsonSerializer.Deserialize<Dictionary<string, ProjectCardStats>>(File.ReadAllText(ProjectStatsCachePath, System.Text.Encoding.UTF8));
            if (map is null) return;
            foreach (var kv in map) _projectStats[kv.Key] = kv.Value;
        }
        catch { }
    }

    private void SaveProjectStatsCache()
    {
        try
        {
            var path = ProjectStatsCachePath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_projectStats), new System.Text.UTF8Encoding(false));
            File.Move(tmp, path, true);
        }
        catch { }
    }

    private void OnLibraryFilterClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string s } && int.TryParse(s, out var v))
        {
            _libraryFilter = v;
            UpdateChipGroup((Button)sender, s);
            RefreshLibraryCards();
        }
    }

    private void OnClearLibraryFiltersClick(object sender, RoutedEventArgs e)
    {
        _libraryFilter = 0;
        _tagFilterId = null;
        _tagFilterSignature = "";
        if (_vm.SearchText.Length > 0) _vm.SearchText = "";
        if (_vm.LibraryFavoriteOnly) _vm.LibraryFavoriteOnly = false;
        if (ChipAllText?.Parent is Button allButton) UpdateChipGroup(allButton, "0");
        RefreshLibraryCards();
        RefreshTagFilters();
    }

    // ───────────── 游戏库：标签、更多菜单、标签编辑弹层 ─────────────

    private List<CardTag> BuildCardTags(GameEntry game)
    {
        var tags = new List<CardTag>();
        // 只有真正能走自研注入并回执成功的路线才显示徽标；MV/MZ/Twine 的内置宿主或未支持目标不冒充已生效。
        if (game.RunInJapanese && OwnLocaleSupport.Evaluate(game).Capability == OwnLocaleCapability.OwnLocaleNativeHook)
            tags.Add(new CardTag("日区启动", "#17140F", "#F5EEE0"));
        if (game.TagIds is not { } ids) return tags;

        var matched = 0;
        var shown = 0;
        foreach (var tag in _tagStore.Tags)
        {
            if (!ids.Any(id => string.Equals(id, tag.Id, StringComparison.OrdinalIgnoreCase))) continue;
            matched++;
            if (shown >= MaxVisibleCardTags) continue;
            var background = LibraryTagStore.NormalizeColor(tag.Color);
            tags.Add(new CardTag(tag.Name, background, UsesDarkText(background) ? "#17140F" : "#FFFFFF"));
            shown++;
        }
        if (matched > shown)
            tags.Add(new CardTag($"+{matched - shown}", "#E4D8BF", "#6E6758"));
        return tags;
    }

    private static bool GameHasTag(GameEntry game, string? tagId) =>
        !string.IsNullOrWhiteSpace(tagId) && game.TagIds is { } ids &&
        ids.Any(id => string.Equals(id, tagId, StringComparison.OrdinalIgnoreCase));

    /// <summary>按 WCAG 相对亮度选深/浅文字，保证六种预设色上的标签都清晰可读。</summary>
    private static bool UsesDarkText(string hex)
    {
        double Channel(int offset)
        {
            var value = Convert.ToByte(hex.Substring(offset, 2), 16) / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }
        var luminance = 0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5);
        return luminance >= 0.179;
    }

    private static SolidColorBrush BrushOf(string hex) => new(Color.FromRgb(
        Convert.ToByte(hex.Substring(1, 2), 16),
        Convert.ToByte(hex.Substring(3, 2), 16),
        Convert.ToByte(hex.Substring(5, 2), 16)));

    /// <summary>重建标签筛选 chips；签名未变时跳过，避免搜索/统计刷新反复替换按钮。</summary>
    private void RefreshTagFilters()
    {
        if (TagFilterBar is null || TagFilterPanel is null) return;
        if (_tagFilterId is not null && _tagStore.FindById(_tagFilterId) is null) _tagFilterId = null;

        var signature = (_tagFilterId ?? "") + "|" + _vm.Games.Count + "|" +
                        string.Join(";", _tagStore.Tags.Select(t =>
                            $"{t.Id}:{t.Name}:{t.Color}:{_vm.Games.Count(g => GameHasTag(g, t.Id))}"));
        if (signature == _tagFilterSignature) return;
        _tagFilterSignature = signature;
        TagFilterPanel.Children.Clear();
        if (_tagStore.Tags.Count == 0)
        {
            TagFilterBar.Visibility = Visibility.Collapsed;
            return;
        }

        TagFilterBar.Visibility = Visibility.Visible;
        TagFilterPanel.Children.Add(CreateTagFilterButton($"全部标签 {_vm.Games.Count}", null, "全部标签"));
        foreach (var tag in _tagStore.Tags)
        {
            var count = _vm.Games.Count(g => GameHasTag(g, tag.Id));
            TagFilterPanel.Children.Add(CreateTagFilterButton($"{tag.Name} {count}", tag, $"筛选标签：{tag.Name}"));
        }
    }

    private Button CreateTagFilterButton(string text, LibraryTag? tag, string accessibleName)
    {
        var active = tag is null
            ? _tagFilterId is null
            : string.Equals(_tagFilterId, tag.Id, StringComparison.OrdinalIgnoreCase);
        var button = new Button
        {
            Content = text,
            Style = (Style)FindResource(active ? "CButtonSignal" : "CButtonPaper"),
            Tag = tag?.Id ?? "",
            Padding = new Thickness(10, 3, 10, 3),
            MinHeight = 0,
            FontSize = 10.5,
            Margin = new Thickness(0, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = tag is null ? "显示全部标签的游戏" : $"只显示含「{tag.Name}」标签的游戏"
        };
        AutomationProperties.SetAutomationId(button, tag is null ? "TagFilterAll" : "TagFilter_" + tag.Id);
        AutomationProperties.SetName(button, accessibleName);
        button.Click += OnTagFilterClick;
        return button;
    }

    private void OnTagFilterClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id }) return;
        _tagFilterId = string.IsNullOrWhiteSpace(id) ? null : id;
        _tagFilterSignature = "";
        RefreshTagFilters();
        RefreshLibraryCards();
    }

    private void OnCardMoreClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: LibraryCard card } button) return;
        var menu = new ContextMenu
        {
            Style = (Style)FindResource("CLibraryContextMenu"),
            PlacementTarget = button,
            Placement = PlacementMode.Bottom
        };

        var edit = CreateCardMenuItem("打标签…", "CardMenuEditTags", "CLibraryMenuItem", card);
        edit.Click += OnCardTagEditClick;

        var japanese = CreateCardMenuItem("日区启动", "CardMenuJapanese", "CLibraryMenuItem", card);
        japanese.IsCheckable = true;
        japanese.IsChecked = card.Game.RunInJapanese;
        var localeSupport = OwnLocaleSupport.Evaluate(card.Game);
        japanese.IsEnabled = localeSupport.Supported;
        japanese.ToolTip = localeSupport.Supported
            ? (localeSupport.Capability == OwnLocaleCapability.ElectronLanguageArgs
                ? localeSupport.Hint
                : localeSupport.Hint)
            : (card.Game.RunInJapanese
                ? "当前路线不支持，已勾选的旧设置不会生效：" + localeSupport.Reason
                : localeSupport.Reason);
        ToolTipService.SetShowOnDisabled(japanese, true);
        japanese.Click += OnCardJapaneseToggleClick;

        var cover = CreateCardMenuItem(string.IsNullOrWhiteSpace(card.Game.CoverPath) ? "添加封面…" : "更换封面…", "CardMenuCover", "CLibraryMenuItem", card);
        cover.Click += OnCardCoverClick;

        var assess = CreateCardMenuItem("体检这个游戏…", "CardMenuAssess", "CLibraryMenuItem", card);
        assess.Click += OnCardAssessClick;

        var remove = CreateCardMenuItem("删除", "CardMenuRemove", "CLibraryMenuItemDanger", card);
        remove.Click += OnCardDeleteClick;

        menu.Items.Add(edit);
        menu.Items.Add(japanese);
        menu.Items.Add(cover);
        menu.Items.Add(assess);
        menu.Items.Add(remove);
        button.ContextMenu = menu;
        menu.IsOpen = true;
        e.Handled = true;
    }

    /// <summary>卡片收藏按钮：VM 负责保存、失败回滚与错误提示；这里只同步卡片显示与（成功后已重建的）顺序。</summary>
    private void OnCardFavoriteClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: LibraryCard card }) return;
        _vm.ToggleFavorite(card.Game);
        card.NotifyFavoriteChanged();
        RefreshLibraryCards();
        e.Handled = true;
    }

    /// <summary>卡片隐藏按钮：VM 负责保存、失败回滚与错误提示；隐藏后在「显示已隐藏」关闭时由重建后的 FilteredGames 从当前列表移除。</summary>
    private void OnCardHideClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: LibraryCard card }) return;
        _vm.ToggleHidden(card.Game);
        card.NotifyHiddenChanged();
        RefreshLibraryCards();
        e.Handled = true;
    }

    private MenuItem CreateCardMenuItem(string header, string automationId, string styleKey, LibraryCard card)
    {
        var item = new MenuItem { Header = header, Tag = card, Style = (Style)FindResource(styleKey) };
        AutomationProperties.SetAutomationId(item, automationId);
        AutomationProperties.SetName(item, header);
        return item;
    }

    private void OnCardTagEditClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: LibraryCard card }) OpenTagEditor(card.Game);
    }

    private void OnCardJapaneseToggleClick(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: LibraryCard card }) return;
        var localeSupport = OwnLocaleSupport.Evaluate(card.Game);
        if (!localeSupport.Supported)
        {
            ThemedDialog.Error(this, "当前游戏不能使用「日区启动」：\n" + localeSupport.Reason, "日区启动不可用");
            return;
        }
        var oldValue = card.Game.RunInJapanese;
        card.Game.RunInJapanese = !oldValue;
        if (!_vm.Library.TrySave(out var error))
        {
            card.Game.RunInJapanese = oldValue;
            RefreshLibraryCards();
            ThemedDialog.Error(this, "未能保存「日区启动」设置，原设置保持不变。\n" + error, "保存失败");
            return;
        }
        RefreshLibraryCards();
    }

    private async void OnCardCoverClick(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: LibraryCard card }) return;
        var file = PickFile("图片|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif|所有文件|*.*", "选择封面图片");
        if (string.IsNullOrWhiteSpace(file)) return;
        try
        {
            var (ok, error) = await _vm.ApplyCoverFromFileAsync(card.Game, file);
            if (!ok)
            {
                ThemedDialog.Error(this, "封面没有更新：" + error, "封面设置失败");
                return;
            }
            card.NotifyCoverChanged();
            RefreshLibraryCards();
        }
        catch (Exception ex)
        {
            ThemedDialog.Error(this, "封面没有更新：" + ex.Message, "封面设置失败");
        }
    }

    private void OnCardAssessClick(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: LibraryCard card }) return;
        _vm.SelectedGame = card.Game;
        if (_vm.AssessGameCommand.CanExecute(null)) _vm.AssessGameCommand.Execute(null);
    }

    private void OnCardDeleteClick(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: LibraryCard card }) return;
        var game = card.Game;
        var title = string.IsNullOrWhiteSpace(game.DisplayTitle) ? game.Title : game.DisplayTitle;
        if (!ThemedDialog.Confirm(this,
                $"从游戏库移除《{title}》？\n只移除库内记录，不删除游戏本体/文件夹；翻译记录会保留。",
                "从游戏库移除"))
            return;

        var id = game.Id;
        if (!_vm.Library.Games.Any(g => string.Equals(g.Id, id, StringComparison.OrdinalIgnoreCase)))
        {
            RefreshLibraryCards();
            return;
        }
        // 只动库内 JSON 与集合，不调用任何文件/目录删除接口。
        if (!_vm.Library.TryRemove(id, out var removeError))
        {
            RefreshLibraryCards();
            ThemedDialog.Error(this, "未能从游戏库移除，游戏库记录保持不变。\n" + removeError, "保存失败");
            return;
        }
        foreach (var g in _vm.Games.Where(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase)).ToList())
            _vm.Games.Remove(g);
        foreach (var g in _vm.FilteredGames.Where(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase)).ToList())
            _vm.FilteredGames.Remove(g);
        if (_vm.SelectedGame is { } selected && string.Equals(selected.Id, id, StringComparison.OrdinalIgnoreCase))
            _vm.SelectedGame = null;
        if (_tagEditorGame is { } editing && string.Equals(editing.Id, id, StringComparison.OrdinalIgnoreCase))
            CloseTagEditor();
        _vm.NotifyLibraryChanged();
        _tagFilterSignature = "";
        RefreshLibraryCards();
    }

    private void OnOpenTagLibraryClick(object sender, RoutedEventArgs e) => OpenTagEditor(null);

    private void OnToggleQueueMapPanelClick(object sender, RoutedEventArgs e)
    {
        if (QueueMapPanel is null) return;
        QueueMapPanel.Visibility = QueueMapPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnToggleProofreadPanelClick(object sender, RoutedEventArgs e)
    {
        if (ProofreadPanel is null) return;
        ProofreadPanel.Visibility = ProofreadPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnProofreadPreviewClick(object sender, RoutedEventArgs e)
    {
        try
        {
            // F-25：默认整个项目（不受当前筛选/3000 条显示上限影响）；关闭“整个项目范围”时传入新 Shell 当前真正显示的筛选行，
            // 而不是 VM 旧 Segments（新 Shell 的筛选/搜索只在本地 TranslateRows 上生效）。
            var preview = _vm.FindReplacePreviewForDefaultScope(TranslateRows.ToList());
            if (!string.IsNullOrWhiteSpace(preview.Error))
                ThemedDialog.Error(this, preview.Error, "查找替换预览");
        }
        catch (Exception ex)
        {
            ThemedDialog.Error(this, "查找替换预览失败：" + ex.Message, "查找替换预览");
        }
    }

    private void OnProofreadDataChanged()
    {
        void Apply()
        {
            try { UpdateTranslateMetrics(); } catch { }
            try { RefreshTranslateRows(); } catch { }
        }
        if (Dispatcher.CheckAccess()) Dispatcher.BeginInvoke(new Action(Apply), System.Windows.Threading.DispatcherPriority.Background);
        else Dispatcher.BeginInvoke(new Action(Apply), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void OpenTagEditor(GameEntry? game)
    {
        _tagEditorGame = game;
        TagEditorTitle.Text = game is null ? "管理自定义标签库" : $"给《{game.DisplayTitle}》打标签";
        _editingTagId = null;
        NewTagNameBox.Text = "";
        HideTagEditorMessage();
        RebuildTagEditorRows();
        if (_tagStore.IsWriteBlocked)
            ShowTagEditorMessage(_tagStore.LastLoadError ?? "标签库当前禁止写入：读取异常，原文件不会被覆盖。请稍后重试或重启。");
        TagEditorOverlay.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (TagEditorOverlay.Visibility == Visibility.Visible) NewTagNameBox.Focus();
        }), DispatcherPriority.Input);
    }

    private void CloseTagEditor()
    {
        if (TagEditorOverlay is null) return;
        TagEditorOverlay.Visibility = Visibility.Collapsed;
        _tagEditorGame = null;
        RefreshLibraryCards();
    }

    private void OnTagEditorDoneClick(object sender, RoutedEventArgs e) => CloseTagEditor();

    private void OnTagEditorBackdropMouseDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CloseTagEditor();
    }

    private void OnTagEditorPanelMouseDown(object sender, MouseButtonEventArgs e) => e.Handled = true;

    private void RebuildTagEditorRows()
    {
        if (TagEditorTagList is null) return;
        TagEditorTagList.Children.Clear();
        var tags = _tagStore.Tags.ToList();
        var hasTags = tags.Count > 0;
        TagEditorEmptyHint.Visibility = hasTags ? Visibility.Collapsed : Visibility.Visible;
        TagEditorTagScroll.Visibility = hasTags ? Visibility.Visible : Visibility.Collapsed;
        if (!hasTags) return;

        var game = _tagEditorGame;
        foreach (var tag in tags)
        {
            if (!string.IsNullOrEmpty(_editingTagId) && string.Equals(_editingTagId, tag.Id, StringComparison.OrdinalIgnoreCase))
            {
                TagEditorTagList.Children.Add(BuildTagEditingRow(tag));
                continue;
            }
            var row = new Border
            {
                Background = BrushOf("#EFE6D4"),
                BorderBrush = BrushOf("#D6CBB5"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 6)
            };
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new Border
            {
                Width = 14,
                Height = 14,
                Background = BrushOf(LibraryTagStore.NormalizeColor(tag.Color)),
                BorderBrush = BrushOf("#17140F"),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 8, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
            content.Children.Add(new TextBlock
            {
                Text = tag.Name,
                Foreground = BrushOf("#17140F"),
                FontSize = 12,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = 380
            });

            var check = new CheckBox
            {
                Style = (Style)FindResource("CCheck"),
                Tag = tag,
                Content = content,
                IsChecked = game is not null && GameHasTag(game, tag.Id),
                IsEnabled = game is not null,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                ToolTip = game is null ? "从游戏卡片「更多 → 打标签」打开后可勾选分配" : $"将「{tag.Name}」分配给当前游戏"
            };
            AutomationProperties.SetAutomationId(check, "TagCheck_" + tag.Id);
            AutomationProperties.SetName(check, tag.Name);
            check.Click += OnTagEditorTagCheckChanged;
            grid.Children.Add(check);

            var delete = new Button
            {
                Content = new TextBlock
                {
                    Text = "删除标签",
                    Foreground = BrushOf("#C8251C"),
                    FontSize = 10.5,
                    FontWeight = FontWeights.Bold,
                    VerticalAlignment = VerticalAlignment.Center
                },
                Tag = tag,
                Style = (Style)FindResource("CButtonPaper"),
                Foreground = BrushOf("#C8251C"),
                BorderBrush = BrushOf("#C8251C"),
                Padding = new Thickness(9, 3, 9, 3),
                MinHeight = 0,
                FontSize = 10.5,
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = $"从标签库删除「{tag.Name}」，并从所有游戏移除该标签"
            };
            AutomationProperties.SetAutomationId(delete, "TagDelete_" + tag.Id);
            AutomationProperties.SetName(delete, $"删除标签：{tag.Name}");
            delete.Click += OnTagEditorDeleteTagClick;
            var edit = new Button
            {
                Content = new TextBlock
                {
                    Text = "编辑", Foreground = BrushOf("#17140F"), FontSize = 10.5,
                    FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center
                },
                Tag = tag, Style = (Style)FindResource("CButtonPaper"), Foreground = BrushOf("#17140F"),
                Padding = new Thickness(9, 3, 9, 3), MinHeight = 0, FontSize = 10.5,
                Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
                ToolTip = $"重命名或改色「{tag.Name}」"
            };
            AutomationProperties.SetAutomationId(edit, "TagEdit_" + tag.Id);
            AutomationProperties.SetName(edit, $"编辑标签：{tag.Name}");
            edit.Click += OnTagEditClick;
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            actions.Children.Add(edit);
            actions.Children.Add(delete);
            Grid.SetColumn(actions, 1);
            grid.Children.Add(actions);

            row.Child = grid;
            TagEditorTagList.Children.Add(row);
        }
        TagEditorTagScroll.ScrollToTop();
    }

    private Border BuildTagEditingRow(LibraryTag tag)
    {
        var row = new Border
        {
            Background = BrushOf("#EFE6D4"), BorderBrush = BrushOf("#C8251C"), BorderThickness = new Thickness(2),
            Padding = new Thickness(9, 8, 8, 8), Margin = new Thickness(0, 0, 0, 6)
        };
        var panel = new StackPanel();
        var top = new StackPanel { Orientation = Orientation.Horizontal };
        var box = new TextBox
        {
            Text = tag.Name, MaxLength = 20, Width = 190, Height = 36, Style = (Style)FindResource("CSearchBox"),
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(box, "编辑标签名称");
        top.Children.Add(box);
        var save = new Button
        {
            Content = new TextBlock { Text = "保存", Foreground = BrushOf("#FFFFFF"), FontWeight = FontWeights.Bold },
            Tag = tag, Style = (Style)FindResource("CButtonSignal"), Padding = new Thickness(12, 4, 12, 4),
            MinHeight = 0, Height = 36, Margin = new Thickness(8, 0, 0, 0)
        };
        AutomationProperties.SetName(save, $"保存标签：{tag.Name}");
        save.Click += (_, _) => SaveTagEdit(tag, box.Text);
        top.Children.Add(save);
        var cancel = new Button
        {
            Content = new TextBlock { Text = "取消", Foreground = BrushOf("#17140F"), FontWeight = FontWeights.Bold },
            Style = (Style)FindResource("CButtonPaper"), Foreground = BrushOf("#17140F"),
            Padding = new Thickness(10, 4, 10, 4), MinHeight = 0, Height = 36, Margin = new Thickness(6, 0, 0, 0)
        };
        AutomationProperties.SetName(cancel, $"取消编辑标签：{tag.Name}");
        cancel.Click += (_, _) => { _editingTagId = null; HideTagEditorMessage(); RebuildTagEditorRows(); };
        top.Children.Add(cancel);
        panel.Children.Add(top);
        var colors = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        foreach (var (label, hex) in TagColorPalette)
        {
            var current = string.Equals(hex, _editingTagColor, StringComparison.OrdinalIgnoreCase);
            var swatch = new Button
            {
                Tag = hex, Style = (Style)FindResource("TagColorButtonStyle"),
                BorderBrush = BrushOf(current ? "#C8251C" : "#17140F"),
                BorderThickness = new Thickness(current ? 3 : 2),
                ToolTip = $"标签颜色：{label} {hex}"
            };
            AutomationProperties.SetName(swatch, $"标签颜色：{label}");
            swatch.Content = new Border { Width = 14, Height = 14, Background = BrushOf(hex) };
            swatch.Click += (s, _) =>
            {
                if (s is not Button { Tag: string picked } b || b.Parent is not Panel parent) return;
                _editingTagColor = LibraryTagStore.NormalizeColor(picked);
                foreach (var btn in parent.Children.OfType<Button>())
                {
                    var active = string.Equals(btn.Tag as string, _editingTagColor, StringComparison.OrdinalIgnoreCase);
                    btn.BorderBrush = BrushOf(active ? "#C8251C" : "#17140F");
                    btn.BorderThickness = new Thickness(active ? 3 : 2);
                }
            };
            colors.Children.Add(swatch);
        }
        panel.Children.Add(colors);
        row.Child = panel;
        return row;
    }

    private void OnTagEditClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: LibraryTag tag }) return;
        _editingTagId = tag.Id;
        _editingTagColor = LibraryTagStore.NormalizeColor(tag.Color);
        HideTagEditorMessage();
        RebuildTagEditorRows();
    }

    private void SaveTagEdit(LibraryTag tag, string? newName)
    {
        if (!_tagStore.TryUpdate(tag.Id, newName, _editingTagColor, out var error))
        {
            ShowTagEditorMessage(error);
            return;
        }
        _editingTagId = null;
        HideTagEditorMessage();
        _tagFilterSignature = "";
        RebuildTagEditorRows();
        RefreshLibraryCards();
    }

    private void OnTagEditorTagCheckChanged(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { Tag: LibraryTag tag } check || _tagEditorGame is not { } game) return;
        var ids = game.TagIds ??= new List<string>();
        var wasTagged = ids.Any(id => string.Equals(id, tag.Id, StringComparison.OrdinalIgnoreCase));
        var wantTagged = check.IsChecked == true;
        if (wasTagged == wantTagged) return;
        ids.RemoveAll(id => string.Equals(id, tag.Id, StringComparison.OrdinalIgnoreCase));
        if (wantTagged) ids.Add(tag.Id);
        HideTagEditorMessage();
        if (!_vm.Library.TrySave(out var error))
        {
            ids.RemoveAll(id => string.Equals(id, tag.Id, StringComparison.OrdinalIgnoreCase));
            if (wasTagged) ids.Add(tag.Id);
            check.IsChecked = wasTagged;
            RefreshLibraryCards();
            ThemedDialog.Error(this, "未能保存标签勾选，原设置保持不变。\n" + error, "保存失败");
            return;
        }
        RefreshLibraryCards();
    }

    private void OnNewTagColorClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string hex }) return;
        _newTagColorHex = LibraryTagStore.NormalizeColor(hex);
        UpdateNewTagColorSelection();
    }

    private void UpdateNewTagColorSelection()
    {
        foreach (var button in new[] { NewTagColorRed, NewTagColorOrange, NewTagColorGreen, NewTagColorBlue, NewTagColorPurple, NewTagColorGray })
        {
            var selected = string.Equals(button.Tag as string, _newTagColorHex, StringComparison.OrdinalIgnoreCase);
            button.BorderBrush = BrushOf(selected ? "#C8251C" : "#17140F");
            button.BorderThickness = new Thickness(selected ? 3 : 2);
        }
        var label = TagColorPalette.FirstOrDefault(p => string.Equals(p.Hex, _newTagColorHex, StringComparison.OrdinalIgnoreCase)).Label;
        if (string.IsNullOrEmpty(label)) label = "自定义";
        NewTagColorHint.Text = $"已选颜色：{label} {_newTagColorHex}";
    }

    private void OnNewTagNameKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        TryAddTagFromEditor();
    }

    private void OnTagEditorAddClick(object sender, RoutedEventArgs e) => TryAddTagFromEditor();

    private void TryAddTagFromEditor()
    {
        LibraryTag? created;
        string error;
        var ok = _tagEditorGame is { } game
            ? LibraryTagCoordinator.TryCreateTagForGame(_vm.Library, _tagStore, game.Id, NewTagNameBox.Text, _newTagColorHex, out created, out error)
            : _tagStore.TryCreate(NewTagNameBox.Text, _newTagColorHex, out created, out error);
        if (!ok || created is null)
        {
            ShowTagEditorMessage(error);
            return;
        }

        NewTagNameBox.Text = "";
        HideTagEditorMessage();
        _tagFilterSignature = "";
        RebuildTagEditorRows();
        TagEditorTagScroll.ScrollToEnd();
        RefreshLibraryCards();
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (TagEditorOverlay.Visibility == Visibility.Visible) NewTagNameBox.Focus();
        }), DispatcherPriority.Input);
    }

    private void OnTagEditorDeleteTagClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: LibraryTag tag }) return;
        if (!ThemedDialog.Confirm(this,
                $"从标签库删除标签「{tag.Name}」？\n会同时从所有游戏移除该标签，不影响游戏文件。",
                "删除标签"))
            return;
        if (!LibraryTagCoordinator.TryDeleteTag(_vm.Library, _tagStore, tag.Id, out var error))
        {
            ShowTagEditorMessage(error);
            return;
        }

        if (string.Equals(_tagFilterId, tag.Id, StringComparison.OrdinalIgnoreCase)) _tagFilterId = null;
        _tagFilterSignature = "";
        HideTagEditorMessage();
        RebuildTagEditorRows();
        RefreshLibraryCards();
    }

    private void ShowTagEditorMessage(string message)
    {
        TagEditorMessage.Text = message;
        TagEditorMessage.Visibility = Visibility.Visible;
    }

    private void HideTagEditorMessage()
    {
        TagEditorMessage.Text = "";
        TagEditorMessage.Visibility = Visibility.Collapsed;
    }

    private void UpdateTranslateMetrics()
    {
        try
        {
            if (PendingValueText is not null) PendingValueText.Text = PendingText;
            if (FailedValueText is not null) FailedValueText.Text = FailedText;
        }
        catch { }
    }

    private void RefreshTranslateRows()
    {
        try
        {
            // _vm.Segments 是 VM 为旧列表截断后的前 3000 条；新前端筛选/计数/搜索必须基于完整项目，再自行限制展示量。
            var source = _vm.Project?.Segments ?? new List<Segment>();
            var allCount = source.Count;
            var pendingCount = source.Count(s => !s.HasTranslation && !s.Excluded);
            var doneCount = source.Count(s => s.HasTranslation);
            var failedCount = source.Count(s => s.Failed);
            if (TranslateAllChipText is not null)
            {
                TranslateAllChipText.Text = $"全部 {allCount:N0}";
                TranslatePendingChipText.Text = $"待翻译 {pendingCount:N0}";
                TranslateDoneChipText.Text = $"已翻译 {doneCount:N0}";
                TranslateFailedChipText.Text = $"失败 {failedCount:N0}";
            }
            var q = TranslateSearchBox?.Text?.Trim() ?? "";
            TranslateRows.Clear();
            const int displayLimit = 3000;
            int matched = 0;
            foreach (var seg in source)
            {
                if (q.Length > 0 && !(seg.Original ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)
                    && !(seg.Translated ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
                var ok = _translateFilter switch
                {
                    1 => !seg.HasTranslation && !seg.Excluded,
                    2 => seg.HasTranslation,
                    3 => seg.Failed,
                    _ => true
                };
                if (!ok) continue;
                matched++;
                if (TranslateRows.Count < displayLimit) TranslateRows.Add(seg);
            }
            if (TranslateLimitHint is not null)
                TranslateLimitHint.Text = matched > displayLimit
                    ? $"当前匹配 {matched:N0} 条，列表仅显示前 {displayLimit:N0} 条，请用搜索或筛选缩小范围"
                    : "";
        if (TranslateEmptyState is not null)
            TranslateEmptyState.Visibility = matched == 0 ? Visibility.Visible : Visibility.Collapsed;
        // F-25：让范围说明/预览子集警告与实际当前翻译列表筛选结果一致（最多显示 displayLimit 条）。
        _vm.SetFindReplaceCurrentFilteredCount(TranslateRows.Count);
        UpdateRetranslateSelectionUi();
    }
    catch { }
}

private void OnTranslateSelectionChanged(object sender, SelectionChangedEventArgs e)
{
    UpdateRetranslateSelectionUi();
}

private void UpdateRetranslateSelectionUi()
{
    if (RetranslateButtonLabel is null || RetranslateButton is null) return;
    var count = TranslateListBox?.SelectedItems?.Count ?? 0;
    RetranslateButtonLabel.Text = count > 0 ? $"重新翻译所选（{count}）" : "重新翻译…";
    AutomationProperties.SetName(RetranslateButton, count > 0 ? $"重新翻译所选（{count}）" : "重新翻译");
}

private async void OnRetranslateClick(object sender, RoutedEventArgs e)
{
    if (_vm.Project is null)
    {
        ThemedDialog.Info(this, "请先选择游戏并提取文本，再重新翻译已有译文。");
        return;
    }
    if (_vm.Busy)
    {
        ThemedDialog.Info(this, "当前有任务正在运行，请等待完成或先停止后再重新翻译。");
        return;
    }
    try
    {
        var selected = TranslateListBox?.SelectedItems.OfType<Segment>().ToList() ?? new List<Segment>();
        List<Segment> scope;
        string label;
        if (selected.Count > 0)
        {
            scope = selected;
            label = $"所选 {selected.Count} 条";
        }
        else
        {
            // 未勾选时用完整项目按当前搜索/筛选匹配，而不是只看列表前 3000 条显示上限。
            var q = TranslateSearchBox?.Text?.Trim() ?? "";
            scope = new List<Segment>();
            foreach (var seg in _vm.Project.Segments)
            {
                if (q.Length > 0 && !(seg.Original ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)
                    && !(seg.Translated ?? "").Contains(q, StringComparison.OrdinalIgnoreCase)) continue;
                var ok = _translateFilter switch
                {
                    1 => !seg.HasTranslation && !seg.Excluded,
                    2 => seg.HasTranslation,
                    3 => seg.Failed,
                    _ => true
                };
                if (ok) scope.Add(seg);
            }
            label = _translateFilter switch
            {
                1 => "当前“待翻译”筛选范围",
                2 => "当前“已翻译”筛选范围",
                3 => "当前“失败”筛选范围",
                _ => q.Length > 0 ? $"当前搜索“{q}”范围" : "当前列表全部条目"
            };
        }
        await _vm.RetranslateSegmentsAsync(scope, label);
    }
    catch (Exception ex)
    {
        ThemedDialog.Error(this, "重新翻译失败：" + ex.Message, "重新翻译");
    }
}

private void OnTranslateFilterClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && int.TryParse(tag, out var f))
        {
            _translateFilter = f;
            UpdateChipGroup((Button)sender, tag);
            RefreshTranslateRows();
        }
    }

    private void OnTranslateSearchChanged(object sender, TextChangedEventArgs e)
    {
        _translateSearchDebounce.Stop();
        _translateSearchDebounce.Start();
    }

    private void OnClearTranslateFiltersClick(object sender, RoutedEventArgs e)
    {
        _translateFilter = 0;
        _translateSearchDebounce.Stop();
        if (TranslateSearchBox is not null && TranslateSearchBox.Text.Length > 0) TranslateSearchBox.Text = "";
        if (TranslateAllChipText?.Parent is Button allButton) UpdateChipGroup(allButton, "0");
        RefreshTranslateRows();
    }

    private readonly Dictionary<TextBox, string> _translationEditSnapshots = new();

    private void OnTranslationEditorGotFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: Segment seg } tb)
        {
            if (!_translationEditSnapshots.ContainsKey(tb))
                _translationEditSnapshots[tb] = seg.Translated ?? "";
            _vm.ProofreadSelectedSegment = seg;
        }
    }

    private void OnTranslationEditorLostFocus(object sender, RoutedEventArgs e)
    {
        if (_vm.Project is null) return;
        var segment = (sender as TextBox)?.DataContext as Segment;
        string? oldSnapshot = null;
        var newText = (sender as TextBox)?.Text;
        if (sender is TextBox textBox && segment is not null && _translationEditSnapshots.TryGetValue(textBox, out var oldValue))
        {
            oldSnapshot = oldValue;
            _translationEditSnapshots.Remove(textBox);
        }
        // M1：手工编辑 runtime-template 时先校验占位符；非法则恢复旧值/空并标 Failed，阻止防抖保存，明确提示。
        if (segment is not null && newText is not null
            && GTBox.Core.Translation.TemplatePlaceholderGuard.IsTemplateKind(segment.Kind)
            && !GTBox.Core.Translation.TemplatePlaceholderGuard.IsAcceptableSegment(segment.Kind, segment.Original, newText))
        {
            var restoredText = oldSnapshot ?? "";
            segment.Translated = restoredText;
            segment.Failed = true;
            segment.Error = GTBox.Core.Translation.TemplatePlaceholderGuard.InvalidMessage;
            if (sender is TextBox tb) tb.Text = restoredText;
            System.Windows.MessageBox.Show(
                System.Windows.Application.Current?.MainWindow, GTBox.Core.Translation.TemplatePlaceholderGuard.InvalidMessage,
                "GTBox · 动态模板占位符", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
            try { UpdateTranslateMetrics(); RefreshTranslateRows(); } catch { }
            return;
        }
        // 失焦不立刻同步写整个项目 JSON（大项目可达40MB）；合并650ms防抖，切游戏/关窗时兜底落盘。
        _pendingEditProject = _vm.Project;
        _editSaveDebounce.Stop();
        _editSaveDebounce.Start();
        _vm.MarkTranslationsEdited();
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                if (segment is not null && oldSnapshot is not null && !string.Equals(oldSnapshot, segment.Translated ?? "", StringComparison.Ordinal))
                {
                    // TwoWay 绑定在 LostFocus 时写回；若此刻绑定已同步则记录历史，否则用 Commit 写回并记录。
                    if (!_vm.NotifyTranslationEdited(segment, oldSnapshot, "inline") && newText is not null)
                        _vm.CommitTranslationEdit(segment, newText, "inline");
                }
            }
            catch { }
            try { UpdateTranslateMetrics(); RefreshTranslateRows(); } catch { }
        }), System.Windows.Threading.DispatcherPriority.Background);
    }

    private void FlushPendingProjectSave()
    {
        _editSaveDebounce.Stop();
        var project = _pendingEditProject;
        if (project is null) return;
        _pendingEditProject = null;
        try { _ = ProjectSaveQueue.Enqueue(project, "editor-lostfocus"); } catch { }
    }

    public void DiscardPendingProjectEdits()
    {
        _editSaveDebounce.Stop();
        _pendingEditProject = null;
    }

    private static void UpdateChipGroup(Button clicked, string activeTag)
    {
        if (clicked.Parent is not Panel panel) return;
        foreach (var b in panel.Children.OfType<Button>())
        {
            var active = string.Equals(b.Tag as string, activeTag, StringComparison.Ordinal);
            b.Background = new SolidColorBrush(active ? Color.FromRgb(0x17, 0x14, 0x0F) : Color.FromRgb(0xEF, 0xE6, 0xD4));
            b.BorderBrush = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F));
            if (b.Content is TextBlock tb)
                tb.Foreground = new SolidColorBrush(active ? Colors.White : Color.FromRgb(0x17, 0x14, 0x0F));
        }
    }

    private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        try { if (e.ClickCount == 2) OnMaxRestore(sender, e); else DragMove(); } catch { }
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaxRestore(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnCardRunClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: LibraryCard card })
        {
            _vm.SelectedGame = card.Game;
            if (card.IsRunAction)
            {
                if (_vm.RunInHostCommand.CanExecute(null)) _vm.RunInHostCommand.Execute(null);
            }
            else _vm.PageIndex = 1;
        }
    }

    private async void OnCardInjectRunClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: LibraryCard card })
            await _vm.InjectRunAsync(card.Game);
    }

    private async void OnCardAttachRunClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: LibraryCard card })
            await _vm.AttachRunningGameAsync(card.Game);
    }

    /// <summary>卡片「运行」→选择弹窗→按独立模式路由（嵌入/启动后附加/仅打开/显式附加已打开）。</summary>
    private async void OnCardRunModeClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: LibraryCard card }) return;
        var game = card.Game;
        var plan = GTBox.Core.Runtime.RuntimeHostPlanner.Plan(game);
        var choices = RunModeChoices.Build(plan, game);
        var dlg = new RunModeDialog(game, choices) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.SelectedMode is not { } mode) return;
        try
        {
            switch (mode)
            {
                case GameRunMode.Embed: await _vm.RunInEmbedModeAsync(game); break;
                case GameRunMode.LaunchAttach: await _vm.LaunchAndAttachAsync(game); break;
                case GameRunMode.LaunchAttachEmbed: await _vm.LaunchAndAttachEmbedAsync(game); break;
                case GameRunMode.OpenOnly: await _vm.OpenGameNormallyAsync(game); break;
                case GameRunMode.AttachExisting: await _vm.AttachExistingGameAsync(game); break;
            }
        }
        catch (Exception ex) { ThemedDialog.Error(this, "运行失败：" + ex.Message); }
    }

    private void OnCardTranslateClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: LibraryCard card })
        {
            _vm.SelectedGame = card.Game;
            _vm.PageIndex = 1;
        }
    }

    private void OnCardSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingLibrarySelection) return;
        if (sender is ListBox { SelectedItem: LibraryCard card }) _vm.SelectedGame = card.Game;
    }

    /// <summary>Round106：同卡已选中时 ListBox 不再触发 SelectionChanged；若当前 Project 为空/空闲，点击同卡显式走 VM 的重试加载路径（不拦截卡片按钮）。</summary>
    private void OnLibraryListPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_vm.SelectedGame is null || _vm.Project is not null || _vm.Busy || _vm.IsProjectLoading) return;
        DependencyObject? d = e.OriginalSource as DependencyObject;
        while (d is not null && d is not ListBoxItem)
        {
            if (d is Button) return;
            d = VisualTreeHelper.GetParent(d);
        }
        if (d is ListBoxItem { DataContext: LibraryCard card } && ReferenceEquals(card.Game, _vm.SelectedGame))
            _vm.SelectedGame = card.Game; // same reference：VM SelectedGame setter 的 Project==null 空闲重试分支
    }

    private void OnOpenTranslationForSelectedClick(object sender, RoutedEventArgs e)
    {
        if (_vm.HasGame) _vm.PageIndex = 1;
    }

    private void OnToolboxTabClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string tag } || !int.TryParse(tag, out var tab)) return;
        ApplyToolboxTab(tab);
    }

    /// <summary>产品入口：供原生宿主覆盖层跳转到工具箱「原生内存」页（P2-5）。</summary>
    public void OpenToolboxNativeMemoryTab()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Show();
        Activate();
        _vm.PageIndex = 3;
        ApplyToolboxTab(5);
    }

    private void ApplyToolboxTab(int tab)
    {
        if (ToolboxTabBar is not null)
        {
            var idx = 0;
            foreach (var b in ToolboxTabBar.Children.OfType<Button>())
            {
                var active = idx == tab;
                b.Background = new SolidColorBrush(active ? Color.FromRgb(0xC8, 0x25, 0x1C) : Color.FromRgb(0xF5, 0xEE, 0xE0));
                b.BorderBrush = new SolidColorBrush(active ? Color.FromRgb(0xC8, 0x25, 0x1C) : Color.FromRgb(0x17, 0x14, 0x0F));
                if (b.Content is TextBlock tb)
                    tb.Foreground = new SolidColorBrush(active ? Colors.White : Color.FromRgb(0x17, 0x14, 0x0F));
                idx++;
            }
        }
        var isClean = tab == 4;
        if (ToolboxCleanPanel is not null) ToolboxCleanPanel.Visibility = isClean ? Visibility.Visible : Visibility.Collapsed;
        if (ToolboxExternalPanel is not null) ToolboxExternalPanel.Visibility = tab == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (ToolboxUnityPanel is not null) ToolboxUnityPanel.Visibility = tab == 3 ? Visibility.Visible : Visibility.Collapsed;
        if (ToolboxPckPanel is not null) ToolboxPckPanel.Visibility = tab == 2 ? Visibility.Visible : Visibility.Collapsed;
        if (ToolboxSavePanel is not null) ToolboxSavePanel.Visibility = tab == 1 ? Visibility.Visible : Visibility.Collapsed;
        if (ToolboxNativeMemoryPanel is not null) ToolboxNativeMemoryPanel.Visibility = tab == 5 ? Visibility.Visible : Visibility.Collapsed;
        if (ToolboxPlaceholder is not null) ToolboxPlaceholder.Visibility = Visibility.Collapsed;
        if (ToolboxPlaceholderTitle is not null)
            ToolboxPlaceholderTitle.Text = tab switch { 1 => "存档修改 · 施工中", _ => "施工中" };
    }

    private static readonly object NativeMemoryConsoleLock = new();
    private bool _nativeMemoryBusy;
    private sealed class NativeMemoryProcessItem
    {
        public int Pid { get; init; }
        public string Label { get; init; } = "";
        public override string ToString() => Label;
    }

    private void OnNativeMemoryRefreshProcesses(object sender, RoutedEventArgs e)
    {
        try
        {
            var items = new List<NativeMemoryProcessItem>();
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.Id <= 4) continue;
                    var title = p.MainWindowTitle;
                    if (string.IsNullOrWhiteSpace(title)) continue;
                    items.Add(new NativeMemoryProcessItem { Pid = p.Id, Label = $"{p.Id} · {p.ProcessName} · {title}" });
                }
                catch { }
            }
            items = items.OrderBy(x => x.Pid).ToList();
            NativeMemoryProcessCombo.ItemsSource = items;
            if (items.Count > 0) NativeMemoryProcessCombo.SelectedIndex = 0;
            NativeMemoryOutputBox.Text = $"已列出 {items.Count} 个带窗口进程；NW.js renderer 等子进程可能需要手工填写 PID。";
        }
        catch (Exception ex) { NativeMemoryOutputBox.Text = "刷新进程失败：" + ex.Message; }
    }

    private void OnNativeMemoryProcessChanged(object sender, SelectionChangedEventArgs e)
    {
        if (NativeMemoryProcessCombo.SelectedItem is NativeMemoryProcessItem item && NativeMemoryPidBox is not null)
            NativeMemoryPidBox.Text = item.Pid.ToString();
    }

    private static bool TryNativeMemoryInt(TextBox? box, out int value)
    {
        value = 0;
        return box is not null && int.TryParse(box.Text.Trim(), out value);
    }

    private async void OnNativeMemoryLocate(object sender, RoutedEventArgs e)
    {
        if (!TryNativeMemoryInt(NativeMemoryPidBox, out var pid) || pid <= 0
            || !TryNativeMemoryInt(NativeMemoryGoldBox, out var gold) || gold <= 0
            || !TryNativeMemoryInt(NativeMemoryStepsBox, out var steps) || steps <= 0)
        {
            NativeMemoryOutputBox.Text = "请填写有效的目标 PID、当前金币、步数（均为正整数）。";
            return;
        }
        await RunNativeMemoryAsync(new[] { "probe", pid.ToString(), "--locate-pair", gold.ToString(), steps.ToString(), "--no-modules" });
    }

    private async void OnNativeMemoryRoundTrip(object sender, RoutedEventArgs e)
    {
        if (!TryNativeMemoryInt(NativeMemoryPidBox, out var pid) || pid <= 0
            || !TryNativeMemoryInt(NativeMemoryGoldBox, out var gold) || gold <= 0
            || !TryNativeMemoryInt(NativeMemoryStepsBox, out var steps) || steps <= 0
            || !TryNativeMemoryInt(NativeMemoryNewGoldBox, out var newGold) || newGold <= 0)
        {
            NativeMemoryOutputBox.Text = "请填写有效的 PID、当前金币、步数、写入新金币。";
            return;
        }
        var confirmed = ThemedDialog.Confirm(this,
            $"原生内存 · 受控写入确认\n\n目标 PID：{pid}\n金币：{gold} → {newGold}（步数参考：{steps}）\n\n将要执行：\n① 只读重定位金币地址\n② 校验旧值后写入新值\n③ 立即读回并自动 Undo 恢复原值\n④ 卸载内置 agent\n\n不会写入存档文件。确认执行？",
            "原生内存 · 写入确认");
        if (!confirmed)
        {
            NativeMemoryOutputBox.Text = "已取消受控写入，未修改目标进程。";
            return;
        }
        await RunNativeMemoryAsync(new[] { "roundtrip-auto", pid.ToString(), gold.ToString(), steps.ToString(), newGold.ToString() });
    }

    private async void OnNativeMemoryPing(object sender, RoutedEventArgs e)
    {
        if (!TryNativeMemoryInt(NativeMemoryPidBox, out var pid) || pid <= 0)
        {
            NativeMemoryOutputBox.Text = "请填写有效的目标 PID。";
            return;
        }
        await RunNativeMemoryAsync(new[] { "agent", "ping", pid.ToString() });
    }

    private void OnNativeMemoryClear(object sender, RoutedEventArgs e) => NativeMemoryOutputBox.Text = "";

    private async Task RunNativeMemoryAsync(string[] args)
    {
        if (_nativeMemoryBusy) { NativeMemoryOutputBox.Text = "上一个 native-memory 操作仍在运行，请等待完成。"; return; }
        _nativeMemoryBusy = true;
        NativeMemoryOutputBox.Text = "运行中...\n";
        try
        {
            var result = await Task.Run(() =>
            {
                lock (NativeMemoryConsoleLock)
                {
                    var oldOut = Console.Out;
                    var oldErr = Console.Error;
                    var sw = new StringWriter();
                    try
                    {
                        Console.SetOut(sw);
                        Console.SetError(sw);
                        var rc = NativeMemoryCommand.Run(args);
                        return (rc, sw.ToString());
                    }
                    finally { Console.SetOut(oldOut); Console.SetError(oldErr); }
                }
            });
            NativeMemoryOutputBox.Text = $"exit={result.Item1}\n{result.Item2}";
            NativeMemoryOutputBox.ScrollToEnd();
        }
        catch (Exception ex) { NativeMemoryOutputBox.Text = "执行失败：" + ex.Message; }
        finally { _nativeMemoryBusy = false; }
    }

    private void OnRestoreBackupInfoClick(object sender, RoutedEventArgs e)
    {
        Info("恢复项目备份可在命令行执行：\nGTBox.exe --cli project --game <游戏目录或exe> --restore 最新\n\n写前会自动备份项目；译文清洗只回滚项目数据，不改游戏文件。");
    }

    // ── 更新与关于 · 旧版本恢复 ──
    /// <summary>刷新“恢复上次版本”按钮可用性与状态；只有 manifest 完整且所有 SHA-256 校验通过时才启用。</summary>
    private void RefreshRestoreBackupState()
    {
        try
        {
            if (RestoreLastVersionButton is null || RestoreBackupStatusText is null) return;
            var text = UpdateService.GetRestoreStatusText(out var canRestore);
            RestoreBackupStatusText.Text = text;
            RestoreLastVersionButton.IsEnabled = canRestore;
        }
        catch (Exception ex)
        {
            try { RestoreLastVersionButton.IsEnabled = false; RestoreBackupStatusText.Text = "检查旧版本备份失败：" + ex.Message; } catch { }
        }
    }

    /// <summary>
    /// 显式恢复上次版本：先确认，再由 UpdateService 校验备份并生成延迟恢复脚本；
    /// 当前进程不直接覆盖正在运行的自身 exe，安排成功后正常关闭，脚本等待退出后替换并重启。
    /// </summary>
    private void OnRestoreLastVersionClick(object sender, RoutedEventArgs e)
    {
        RefreshRestoreBackupState();
        var backup = UpdateService.FindLatestValidBackup();
        if (backup is null)
        {
            Info("没有找到完整且校验通过的旧版本备份。每次开始更新前会自动备份当前程序；备份缺失或损坏时不会执行恢复。");
            return;
        }
        if (_vm.UpdateDownloading || _vm.UpdateInstalling || _vm.UpdateBusy || UpdateService.IsUpdateInProgress())
        {
            Info("当前正在下载、安装或检查更新，请等更新流程结束后再恢复旧版本。");
            return;
        }
        var when = DateTime.TryParse(backup.Manifest.CreatedAt, out var t) ? t.ToString("yyyy-MM-dd HH:mm:ss") : backup.Manifest.CreatedAt;
        var ok = Confirm(
            $"将恢复到备份的旧版本 v{backup.Manifest.FromVersion}（备份时间 {when}）。\n\n" +
            $"备份位置：{backup.DirectoryPath}\n" +
            "GTBox 会先关闭，随后等待进程退出，把备份中的 GTBox.exe / gtbox-cli.exe 复制回当前安装目录并要求 SHA-256 校验一致，成功后自动重启旧版本。\n\n" +
            "恢复期间请勿启动其他 GTBox。若恢复失败，过程会记录到 data\\logs\\restore.log。\n\n是否继续？",
            "恢复上次版本");
        if (!ok) return;

        if (!UpdateService.TryScheduleRestoreLastBackup(out var message))
        {
            RefreshRestoreBackupState();
            ThemedDialog.Error(this, "无法恢复上次版本：\n" + message);
            return;
        }
        Info(message);
        System.Windows.Application.Current?.Shutdown();
    }

    private void OnGlossaryTabClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && int.TryParse(tag, out var tab))
        {
            if (tab == 0) _vm.IsGameTab = true; else _vm.IsGlobalTab = true;
            ApplyGlossaryTabVisuals(tab);
        }
    }

    private void ApplyGlossaryTabVisuals(int tab)
    {
        if (GlossaryTabBar is null) return;
        var idx = 0;
        foreach (var b in GlossaryTabBar.Children.OfType<Button>())
        {
            var active = idx == tab;
            b.Background = new SolidColorBrush(active ? Color.FromRgb(0x17, 0x14, 0x0F) : Color.FromRgb(0xEF, 0xE6, 0xD4));
            b.BorderBrush = new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F));
            if (b.Content is TextBlock tb)
                tb.Foreground = new SolidColorBrush(active ? Colors.White : Color.FromRgb(0x17, 0x14, 0x0F));
            idx++;
        }
    }

    /// <summary>术语表单元格改完暂存并延迟保存（复用原 MainViewModel.SaveGlossaryDebounced）。</summary>
    private void OnGlossaryCellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction == DataGridEditAction.Commit) _vm.SaveGlossaryDebounced();
    }

    private List<GlossaryEntry> SelectedGlossary() =>
        GlossaryDataGrid?.SelectedItems.OfType<GlossaryEntry>().ToList() ?? new List<GlossaryEntry>();

    private void OnGlossarySelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateGlossaryActionButtons();

    private void OnGlossarySuggestionAddClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: GlossarySuggestionRow row }) _vm.AddSuggestion(row);
    }

    private void UpdateGlossaryActionButtons()
    {
        var hasSelection = SelectedGlossary().Count > 0;
        foreach (var button in new[]
                 {
                     GlossaryDeleteSelectedButton, GlossaryEnableSelectedButton, GlossaryDisableSelectedButton,
                     GlossaryLockSelectedButton, GlossaryUnlockSelectedButton
                 })
        {
            if (button is not null) button.IsEnabled = hasSelection;
        }
    }

    private void OnGlossaryDeleteSelected(object sender, RoutedEventArgs e) => _vm.DeleteGlossaryRange(SelectedGlossary());
    private void OnGlossaryEnableSelected(object sender, RoutedEventArgs e) => _vm.SetGlossaryEnabled(SelectedGlossary(), true);
    private void OnGlossaryDisableSelected(object sender, RoutedEventArgs e) => _vm.SetGlossaryEnabled(SelectedGlossary(), false);
    private void OnGlossaryLockSelected(object sender, RoutedEventArgs e) => _vm.SetGlossaryLocked(SelectedGlossary(), true);
    private void OnGlossaryUnlockSelected(object sender, RoutedEventArgs e) => _vm.SetGlossaryLocked(SelectedGlossary(), false);

    private void OnSettingsSectionClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && int.TryParse(tag, out var section))
            _vm.SettingsSectionIndex = Math.Clamp(section, 0, 4);
    }

    // ── 更新与关于 · 页内操作 ──
    private void OnOpenGitHubClick(object sender, RoutedEventArgs e) => OpenExternalUrl("https://github.com/FunnyGold/GTBox");

    private void OnOpenGitHubIssuesClick(object sender, RoutedEventArgs e) => OpenExternalUrl("https://github.com/FunnyGold/GTBox/issues");

    /// <summary>Round105：开源组件卡片各上游地址打开按钮（Tag=URL；不自动打开，失败提示）。</summary>
    private void OnOpenOpenSourceClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string url } && !string.IsNullOrWhiteSpace(url))
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { ThemedDialog.Error(this, "打开链接失败：" + ex.Message); }
        }
    }

    private void OpenExternalUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { ThemedDialog.Error(this, "打开链接失败：" + ex.Message); }
    }

    private void OnCopyDiagnosticsClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("GTBox 诊断信息");
            sb.AppendLine("版本：" + _vm.CurrentVersionText);
            sb.AppendLine("运行环境：" + Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? " · x64" : " · x86"));
            sb.AppendLine("数据目录：" + GTBox.Core.AppPaths.DataDir);
            sb.AppendLine("游戏库：" + _vm.Games.Count + " 个游戏");
            if (_vm.SelectedGame is not null)
                sb.AppendLine("当前选中：" + _vm.SelectedGame.Title + " · " + _vm.SelectedGame.EngineName);
            Clipboard.SetText(sb.ToString());
            ThemedDialog.Info(this, "诊断信息已复制到剪贴板。");
        }
        catch (Exception ex) { ThemedDialog.Error(this, "复制诊断信息失败：" + ex.Message); }
    }

    // ── IUiService（新 Shell 自己的实现；不依赖旧 MainWindow） ──
    public string? PickFile(string filter, string title)
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = filter, Title = title };
        return d.ShowDialog(this) == true ? d.FileName : null;
    }

    public string? PickFolder(string title, string? initialDirectory = null)
    {
        var d = new Microsoft.Win32.OpenFolderDialog { Title = title };
        if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
            d.InitialDirectory = initialDirectory;
        return d.ShowDialog(this) == true ? d.FolderName : null;
    }

    public string? SaveFile(string filter, string defaultName, string title, string? initialDirectory = null)
    {
        var d = new Microsoft.Win32.SaveFileDialog { Filter = filter, FileName = defaultName, Title = title };
        if (!string.IsNullOrWhiteSpace(initialDirectory) && Directory.Exists(initialDirectory))
            d.InitialDirectory = initialDirectory;
        return d.ShowDialog(this) == true ? d.FileName : null;
    }

    public bool Confirm(string message, string title = "确认") => ThemedDialog.Confirm(this, message, title);
    public string? ChooseTranslationTransferFormat(string mode, string? suggested, string? detail)
    {
        var d = new TranslationTransferDialog(mode, suggested, detail) { Owner = this };
        return d.ShowDialog() == true ? d.SelectedFormat : null;
    }
    public string? ChooseTranslationProjectFile(GameEntry game, IReadOnlyList<GTBox.Core.Storage.ProjectCandidate> candidates, string? rememberedPath)
    {
        var d = new TranslationProjectChoiceDialog(game, candidates, rememberedPath) { Owner = this };
        return d.ShowDialog() == true ? d.SelectedPath : null;
    }
    public bool? ChooseLegacyMigration(IReadOnlyList<GTBox.Core.Storage.LegacyProjectInfo> items)
    {
        var d = new LegacyMigrationDialog(items) { Owner = this };
        return d.ShowDialog() == true;
    }
    private async void OnSwitchTranslationFileClick(object sender, RoutedEventArgs e)
    {
        try { await _vm.SwitchTranslationFileAsync(); }
        catch (Exception ex) { ThemedDialog.Error(this, "选择翻译文件失败：" + ex.Message); }
    }
    public void Info(string message) => ThemedDialog.Info(this, message);
    public void Error(string message) => ThemedDialog.Error(this, message);
    public void OpenFolder(string path) { try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { } }
    public void OpenUrl(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }
}
