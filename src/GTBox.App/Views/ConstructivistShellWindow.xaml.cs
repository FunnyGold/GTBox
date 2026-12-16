using System.Diagnostics;
using System.IO;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GTBox.Core.Models;
using GTBox.Core.NativeMemory;
using GTBox.Core.Storage;

namespace GTBox.App.Views;

/// <summary>新前端 Shell（从零按 DrawAI 02 画板搭建；不复用旧 MainWindow.xaml 视觉树）。</summary>
public partial class ConstructivistShellWindow : Window, IUiService, System.ComponentModel.INotifyPropertyChanged
{
    private readonly MainViewModel _vm;
    private int _libraryFilter; // 0 全部 / 1 已译完 / 2 翻译中 / 3 未翻译 / 4 不可运行
    private int _translateFilter; // 0 全部 / 1 待翻译 / 2 已翻译 / 3 失败
    public ObservableCollection<Segment> TranslateRows { get; } = new();
    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
    public string PendingText => Math.Max(0, (_vm.Project?.Total ?? 0) - (_vm.Project?.DoneCount ?? 0)).ToString("N0");
    public string FailedText => _vm.Segments.Count(s => s.Failed).ToString("N0");

    public sealed class LibraryCard
    {
        public GameEntry Game { get; init; } = null!;
        public string Title => Game.DisplayTitle;
        public string EngineName => Game.EngineName;
        public string CoverPath => Game.CoverPath;
        public string Meta { get; init; } = "";
        public string StatusText { get; init; } = "";
        public Brush StatusBrush { get; init; } = Brushes.Gray;
        public double Progress { get; init; }
        public string ActionLabel { get; init; } = "";
        public bool IsRunAction { get; init; }
        public Brush ActionBackground => IsRunAction ? new SolidColorBrush(Color.FromRgb(0xC8, 0x25, 0x1C)) : new SolidColorBrush(Color.FromRgb(0x17, 0x14, 0x0F));
        public Brush ActionForeground => IsRunAction ? Brushes.White : new SolidColorBrush(Color.FromRgb(0xF5, 0xEE, 0xE0));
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
    };

    public ConstructivistShellWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel(this);
        DataContext = _vm;
        PreviewKeyDown += OnGlobalKeyDown;
        _vm.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MainViewModel.SearchText)) RefreshLibraryCards(); };
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.Project) or nameof(MainViewModel.SelectedGame))
            {
                UpdateTranslateMetrics();
                RefreshTranslateRows();
            }
        };
        _vm.FilteredGames.CollectionChanged += (_, _) => RefreshLibraryCards();
        _vm.Segments.CollectionChanged += (_, _) => RefreshTranslateRows();
        RefreshLibraryCards();
        RefreshTranslateRows();
        // 新前端进入时默认选中第一项，保证翻译中心能直接显示真实项目/进度（旧窗口的选择仍可被用户点击替换）。
        if (_vm.SelectedGame is null && _vm.FilteredGames.Count > 0) _vm.SelectedGame = _vm.FilteredGames[0];
        UpdateTranslateMetrics();
        if (int.TryParse(Environment.GetEnvironmentVariable("GTBOX_NEWFRONT_PAGE"), out var startPage))
            _vm.PageIndex = Math.Clamp(startPage, 0, 4);
        if (int.TryParse(Environment.GetEnvironmentVariable("GTBOX_NEWFRONT_SETTINGS_SECTION"), out var settingsSection))
            _vm.SettingsSectionIndex = Math.Clamp(settingsSection, 0, 5);
        var globalGlossary = string.Equals(Environment.GetEnvironmentVariable("GTBOX_NEWFRONT_GLOSSARY_TAB"), "global", StringComparison.OrdinalIgnoreCase);
        if (globalGlossary)
            _vm.IsGlobalTab = true;
        ApplyGlossaryTabVisuals(globalGlossary ? 1 : 0);
        if (int.TryParse(Environment.GetEnvironmentVariable("GTBOX_NEWFRONT_TOOLBOX_TAB"), out var toolboxTab))
            ApplyToolboxTab(Math.Clamp(toolboxTab, 0, 5));
    }

    private void OnGlobalKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.K && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            e.Handled = true;
            OpenCommandPalette();
        }
    }

    private void OnOpenCommandPaletteClick(object sender, RoutedEventArgs e) => OpenCommandPalette();

    private void OpenCommandPalette() => new CommandPalette(_vm) { Owner = this }.ShowDialog();

    private void RefreshLibraryCards()
    {
        try
        {
            var cards = new List<LibraryCard>();
            foreach (var g in _vm.FilteredGames.ToList())
            {
                TranslationProject p;
                try { p = ProjectStore.Load(g.Id) ?? new TranslationProject { GameId = g.Id }; }
                catch { p = new TranslationProject { GameId = g.Id }; }
                var total = p.Total;
                var done = p.DoneCount;
                var pct = total > 0 ? Math.Round(done * 100.0 / total, 1) : 0;
                var runnable = g.Exists;
                var translated = total > 0 && done > 0;
                var bucket = !runnable ? 4 : (total > 0 && done >= total ? 1 : (translated ? 2 : 3));
                if (_libraryFilter != 0 && bucket != _libraryFilter) continue;
                var meta = total > 0 ? $"{total:N0} 条 · 已译 {pct:0.#}%" : "尚未提取 · 可扫描";
                var status = !runnable ? "不可运行" : (translated ? "可运行" : "待翻译");
                var brush = !runnable || !translated ? new SolidColorBrush(Color.FromRgb(0xC8, 0x25, 0x1C)) : new SolidColorBrush(Color.FromRgb(0x35, 0x58, 0x3F));
                cards.Add(new LibraryCard
                {
                    Game = g, Meta = meta, StatusText = status, StatusBrush = brush, Progress = pct,
                    ActionLabel = translated && runnable ? "注入运行" : "开始翻译",
                    IsRunAction = translated && runnable
                });
            }
            LibraryCards.Clear();
            foreach (var c in cards) LibraryCards.Add(c);
            if (ChipAllText is not null)
            {
                ChipAllText.Text = $"全部 {_vm.DesignTotalGamesText}";
                ChipDoneText.Text = $"已译完 {_vm.DesignCompletedProjectsText}";
                ChipUntranslatedText.Text = $"未翻译 {_vm.FilteredGames.Count(c => { try { return c.Exists && (ProjectStore.Load(c.Id)?.DoneCount ?? 0) == 0; } catch { return false; } })}";
                ChipBrokenText.Text = $"不可运行 {_vm.DesignTotalGames - _vm.DesignRunnableGames}";
            }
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
        }
        catch { }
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

    private void OnTranslateSearchChanged(object sender, TextChangedEventArgs e) => RefreshTranslateRows();

    private void OnTranslationEditorLostFocus(object sender, RoutedEventArgs e)
    {
        if (_vm.Project is null) return;
        try { ProjectStore.Save(_vm.Project); } catch { }
        _vm.MarkTranslationsEdited();
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try { UpdateTranslateMetrics(); RefreshTranslateRows(); } catch { }
        }), System.Windows.Threading.DispatcherPriority.Background);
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

    private void OnCardSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is ListBox { SelectedItem: LibraryCard card }) _vm.SelectedGame = card.Game;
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

    private void OnGlossaryDeleteSelected(object sender, RoutedEventArgs e) => _vm.DeleteGlossaryRange(SelectedGlossary());
    private void OnGlossaryEnableSelected(object sender, RoutedEventArgs e) => _vm.SetGlossaryEnabled(SelectedGlossary(), true);
    private void OnGlossaryDisableSelected(object sender, RoutedEventArgs e) => _vm.SetGlossaryEnabled(SelectedGlossary(), false);
    private void OnGlossaryLockSelected(object sender, RoutedEventArgs e) => _vm.SetGlossaryLocked(SelectedGlossary(), true);
    private void OnGlossaryUnlockSelected(object sender, RoutedEventArgs e) => _vm.SetGlossaryLocked(SelectedGlossary(), false);

    private void OnSettingsSectionClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && int.TryParse(tag, out var section))
            _vm.SettingsSectionIndex = Math.Clamp(section, 0, 5);
    }

    // ── IUiService（新 Shell 自己的实现；不依赖旧 MainWindow） ──
    public string? PickFile(string filter, string title)
    {
        var d = new Microsoft.Win32.OpenFileDialog { Filter = filter, Title = title };
        return d.ShowDialog(this) == true ? d.FileName : null;
    }

    public string? PickFolder(string title)
    {
        var d = new Microsoft.Win32.OpenFolderDialog { Title = title };
        return d.ShowDialog(this) == true ? d.FolderName : null;
    }

    public string? SaveFile(string filter, string defaultName, string title)
    {
        var d = new Microsoft.Win32.SaveFileDialog { Filter = filter, FileName = defaultName, Title = title };
        return d.ShowDialog(this) == true ? d.FileName : null;
    }

    public bool Confirm(string message, string title = "确认") => ThemedDialog.Confirm(this, message, title);
    public void Info(string message) => ThemedDialog.Info(this, message);
    public void Error(string message) => ThemedDialog.Error(this, message);
    public void OpenFolder(string path) { try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); } catch { } }
    public void OpenUrl(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }
}
