using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Controls;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

public partial class MainWindow : Window, IUiService
{
    private readonly MainViewModel _vm;

    /// <summary>候选区一展开就滚到可见位置（矮窗口也能看到表格）。</summary>
    private void OnCandidatesExpanded(object sender, RoutedEventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            try { CandidatesExpander.BringIntoView(); } catch { }
        }), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    public bool ConfirmPatch(string scope, PatchResult preview, IReadOnlyList<string> skipped)
        => new PatchPreviewWindow(scope, preview, skipped) { Owner = this }.ShowDialog() == true;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel(this);
        DataContext = _vm;
        SizeChanged += (_, _) =>
        {
            var compact = ActualWidth < 1160;
            NavigationColumn.Width = new GridLength(compact ? 145 : 168);
            GameDetails.Width = compact ? 246 : 290;
        };
        PreviewKeyDown += OnGlobalKeyDown;
        // 新增术语后：滚到新行、选中、直接进入编辑（每个单元格都是双击编辑，这里替用户双击一次）
        _vm.GlossaryEntryAdded += entry => Dispatcher.BeginInvoke(new Action(() =>
        {
            try
            {
                GlossaryGrid.ScrollIntoView(entry);
                GlossaryGrid.SelectedItem = entry;
                GlossaryGrid.Focus();
                var row = GlossaryGrid.ItemContainerGenerator.ContainerFromItem(entry) as DataGridRow;
                if (row is not null)
                {
                    row.IsSelected = true;
                    GlossaryGrid.CurrentCell = new DataGridCellInfo(entry, GlossaryGrid.Columns[1]);
                    GlossaryGrid.BeginEdit();
                }
            }
            catch { }
        }), System.Windows.Threading.DispatcherPriority.Background);
        Loaded += (_, _) =>
        {
            Width = Math.Max(MinWidth, _vm.Settings.WindowWidth > 0 ? _vm.Settings.WindowWidth : Width);
            Height = Math.Max(MinHeight, _vm.Settings.WindowHeight > 0 ? _vm.Settings.WindowHeight : Height);
            _vm.ShowStartupNotices();
        };
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _vm.Settings.WindowWidth = Width;
        _vm.Settings.WindowHeight = Height;
        _vm.StopOverlaySession();
        _vm.StopServer();
        _vm.OnClosing();
        base.OnClosing(e);
    }

    // ───────────── 最大化时贴合工作区（不被任务栏遮挡）─────────────

    private const int WM_GETMINMAXINFO = 0x0024;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int x; public int y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(hwnd)?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WM_GETMINMAXINFO) return IntPtr.Zero;

        var monitor = MonitorFromWindow(hwnd, 2);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(monitor, ref info)) return IntPtr.Zero;

        var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
        mmi.ptMaxPosition.x = info.rcWork.Left - info.rcMonitor.Left;
        mmi.ptMaxPosition.y = info.rcWork.Top - info.rcMonitor.Top;
        mmi.ptMaxSize.x = info.rcWork.Right - info.rcWork.Left;
        mmi.ptMaxSize.y = info.rcWork.Bottom - info.rcWork.Top;
        Marshal.StructureToPtr(mmi, lParam, true);
        handled = true;
        return IntPtr.Zero;
    }

    // ───────────── 自绘标题栏 ─────────────

    private void OnTitleBarMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ToggleMaximize();
            return;
        }
        if (e.ButtonState == MouseButtonState.Pressed) DragMove();
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeRestore(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize()
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (MaxGlyph is null) return;
        var maximized = WindowState == WindowState.Maximized;
        MaxGlyph.Data = Geometry.Parse(maximized
            ? "M 3 1 L 10 1 L 10 8 L 8 8 M 1 3 L 8 3 L 8 10 L 1 10 Z"
            : "M 1 1 L 10 1 L 10 10 L 1 10 Z");
        MaxButton.ToolTip = maximized ? "还原" : "最大化";
        AutomationProperties.SetName(MaxButton, maximized ? "还原" : "最大化");
    }

    // ───────────── 拖拽 ─────────────

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        var items = e.Data.GetData(DataFormats.FileDrop) as string[];
        if (items is null) return;
        foreach (var path in items)
        {
            try
            {
                if (File.Exists(path))
                {
                    if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        await _vm.AddGameByPathAsync(path);
                    else
                        Info("请拖入游戏主程序（.exe）或游戏文件夹。");
                }
                else if (Directory.Exists(path))
                {
                    var exes = EngineDetector.FindCandidateExes(path);
                    if (exes.Count > 0) await _vm.AddGameByPathAsync(exes[0]);
                    else await _vm.AddFolderByPathAsync(path);
                }
            }
            catch (Exception ex)
            {
                Error("处理拖入项失败：" + ex.Message);
            }
        }
    }

    // ───────────── 列表里的按钮 ─────────────

    private async void OnRestoreBackupClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if ((sender as FrameworkElement)?.Tag is BackupManifest m)
                await _vm.RestoreBackupAsync(m);
        }
        catch (Exception ex)
        {
            Error("还原失败：" + ex.Message);
        }
    }

    /// <summary>点「按文件…」：把这一行的 ContextMenu 弹出来（左键也能开，不必右键）。</summary>
    private void OnBackupFileMenuClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.ContextMenu is ContextMenu cm)
        {
            cm.PlacementTarget = b;
            cm.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            cm.IsOpen = true;
        }
    }

    /// <summary>菜单里点了某个文件：只还原它。</summary>
    private async void OnRestoreBackupFileClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if (sender is not MenuItem mi || mi.Tag is not BackupFileEntry entry) return;
            // ContextMenu 的 PlacementTarget 是那一行的按钮，它的 DataContext 才是这份备份
            if (mi.Parent is ContextMenu cm && cm.PlacementTarget is FrameworkElement fe &&
                fe.DataContext is BackupManifest mf)
                await _vm.RestoreBackupFileAsync(mf, entry.Path);
        }
        catch (Exception ex)
        {
            Error("还原单个文件失败：" + ex.Message);
        }
    }


    private void OnDeleteBackupClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is BackupManifest m) _vm.DeleteBackup(m);
    }

    private void OnClearBackupsClick(object sender, RoutedEventArgs e) => _vm.ClearBackups();

    private void OnPruneBackupsClick(object sender, RoutedEventArgs e) => _vm.PruneBackups();

    private async void OnRestoreSaveClick(object sender, RoutedEventArgs e)
    {
        try
        {
            if ((sender as FrameworkElement)?.Tag is SaveBackupInfo m)
                await _vm.RestoreSaveAsync(m);
        }
        catch (Exception ex)
        {
            Error("还原存档失败：" + ex.Message);
        }
    }

    private Point _queueDragStart;
    private QueueItem? _queueDragItem;

    /// <summary>术语表单元格改完自动保存（延迟 800ms，避免每敲一个字符都写盘）。</summary>
    private void OnGlossaryCellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction != DataGridEditAction.Commit) return;
        if (DataContext is MainViewModel vm) vm.SaveGlossaryDebounced();
    }

    private void OnTranslationCellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction != DataGridEditAction.Commit) return;
        // 手改过译文就等于还没回写：流程条上的「已写入」要撤掉
        if (DataContext is MainViewModel vm) vm.MarkTranslationsEdited();
    }

    private void OnQueueMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: QueueItem item })
        {
            _queueDragStart = e.GetPosition(null);
            _queueDragItem = item;
        }
    }

    private void OnQueueMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _queueDragItem is null) return;
        var pos = e.GetPosition(null);
        if (Math.Abs(pos.X - _queueDragStart.X) < 4 && Math.Abs(pos.Y - _queueDragStart.Y) < 4) return;
        DragDrop.DoDragDrop((DependencyObject)sender, _queueDragItem, DragDropEffects.Move);
    }

    private void OnQueueDrop(object sender, DragEventArgs e)
    {
        if (_queueDragItem is null) return;
        if ((e.OriginalSource as FrameworkElement)?.DataContext is not QueueItem target) return;
        if (DataContext is MainViewModel vm)
        {
            var from = vm.TranslationQueue.IndexOf(_queueDragItem);
            var to = vm.TranslationQueue.IndexOf(target);
            vm.MoveQueueItem(from, to);
        }
        _queueDragItem = null;
    }
    private static QueueItem? ItemFromMenu(object sender)
    {
        if (sender is MenuItem mi && mi.Parent is ContextMenu cm &&
            cm.PlacementTarget is FrameworkElement fe && fe.DataContext is QueueItem item)
            return item;
        return null;
    }

    private void OnQueueDuplicate(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) vm.DuplicateQueueItem(ItemFromMenu(sender));
    }

    private void OnQueueToggle(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) vm.ToggleQueueItem(ItemFromMenu(sender));
    }

    private void OnQueueRemove(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) vm.RemoveQueueItem(ItemFromMenu(sender));
    }
    private void OnQueueRenameStart(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2) return;
        if (sender is FrameworkElement { DataContext: QueueItem item })
        {
            item.IsEditing = true;
            e.Handled = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (sender is FrameworkElement fe && fe.Parent is Panel panel)
                    panel.Children.OfType<TextBox>().FirstOrDefault()?.Focus();
            }), System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    private void OnQueueRenameKey(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        CommitQueueRename(sender);
        e.Handled = true;
    }

    private void OnQueueRenameLost(object sender, RoutedEventArgs e) => CommitQueueRename(sender);

    private void CommitQueueRename(object sender)
    {
        if (sender is FrameworkElement { DataContext: QueueItem item })
        {
            item.IsEditing = false;
            (DataContext as MainViewModel)?.SaveQueueNow();
        }
    }
    private void OnAddSuggestionClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: GlossarySuggestionRow row } && DataContext is MainViewModel vm)
            vm.AddSuggestion(row);
    }
    private void OnQueueMoveUp(object sender, RoutedEventArgs e) => MoveQueue(sender, -1);

    private void OnQueueMoveDown(object sender, RoutedEventArgs e) => MoveQueue(sender, 1);

    private void MoveQueue(object sender, int direction)
    {
        if (DataContext is MainViewModel vm && (sender as FrameworkElement)?.Tag is QueueItem item)
            vm.MoveQueueWithinGroup(item, direction);
    }

    private void OnQueueTop(object sender, RoutedEventArgs e) => MoveQueueEdge(sender, true);

    private void OnQueueBottom(object sender, RoutedEventArgs e) => MoveQueueEdge(sender, false);

    private void MoveQueueEdge(object sender, bool toTop)
    {
        if (DataContext is MainViewModel vm && (sender as FrameworkElement)?.Tag is QueueItem item)
            vm.MoveQueueToEdge(item, toTop);
    }

    private void OnGlossarySetGlobal(object sender, RoutedEventArgs e) => SetGlossaryScope(false);

    private void OnGlossarySetGame(object sender, RoutedEventArgs e) => SetGlossaryScope(true);

    private void SetGlossaryScope(bool toGame)
    {
        if (DataContext is not MainViewModel vm) return;
        vm.SetGlossaryScope(GlossaryGrid.SelectedItems.OfType<GlossaryEntry>().ToList(), toGame);
    }

    private void OnHistoryRerun(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2) return;
        if (DataContext is MainViewModel vm && (sender as FrameworkElement)?.DataContext is QueueHistoryEntry entry)
            vm.RerunHistory(entry);
        e.Handled = true;
    }
    private void OnClearQueueHistory(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) vm.ClearQueueHistory();
    }
    /// <summary>表格选中行数变化 → 通知 VM（批量操作条据此显示/隐藏）。</summary>
    private void OnGlossarySelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        try { vm.SetGlossarySelectionCount(GlossaryGrid.SelectedItems.Count); } catch { }
    }

    private void OnGlossaryEnableSelected(object sender, RoutedEventArgs e) => ToggleGlossaryEnabled(true);
    private void OnGlossaryDisableSelected(object sender, RoutedEventArgs e) => ToggleGlossaryEnabled(false);

    private void OnGlossaryLockSelected(object sender, RoutedEventArgs e) => ToggleGlossaryLocked(true);

    private void OnGlossaryUnlockSelected(object sender, RoutedEventArgs e) => ToggleGlossaryLocked(false);

    private void ToggleGlossaryLocked(bool locked)
    {
        if (DataContext is not MainViewModel vm) return;
        vm.SetGlossaryLocked(GlossaryGrid.SelectedItems.OfType<GTBox.Core.Models.GlossaryEntry>().ToList(), locked);
    }

    private void ToggleGlossaryEnabled(bool enabled)
    {
        if (DataContext is not MainViewModel vm) return;
        vm.SetGlossaryEnabled(GlossaryGrid.SelectedItems.OfType<GlossaryEntry>().ToList(), enabled);
    }
    private void OnDeleteGlossarySelected(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        var selected = GlossaryGrid.SelectedItems.OfType<GlossaryEntry>().ToList();
        vm.DeleteGlossaryRange(selected);
    }
    private void OnDeleteGlossaryClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is GlossaryEntry g)
            _vm.RemoveGlossaryCommand.Execute(g);
    }

    // ───────────── IUiService ─────────────

    public string? PickFile(string filter, string title)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = filter, Title = title, CheckFileExists = true };
        return dlg.ShowDialog(this) == true ? dlg.FileName : null;
    }

    public string? PickFolder(string title)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = title, Multiselect = false };
        return dlg.ShowDialog(this) == true ? dlg.FolderName : null;
    }

    public string? SaveFile(string filter, string defaultName, string title)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { Filter = filter, FileName = defaultName, Title = title, OverwritePrompt = true };
        return dlg.ShowDialog(this) == true ? dlg.FileName : null;
    }

    public bool Confirm(string message, string title = "确认")
        => ThemedDialog.Confirm(this, message, title);

    public void Info(string message)
        => ThemedDialog.Info(this, message);

    public void Error(string message)
        => ThemedDialog.Error(this, message);

    public void OpenFolder(string path)
    {
        try
        {
            if (Directory.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { Error("打开目录失败：" + ex.Message); }
    }

    public void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) { Error("打开链接失败：" + ex.Message); }
    }

    private void OnGoGlossaryClick(object sender, RoutedEventArgs e) => _vm.PageIndex = 2;

    private void OnGoTranslateClick(object sender, RoutedEventArgs e) => _vm.PageIndex = 1;

    private void OnGlobalKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.K &&
            (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) != 0)
        {
            e.Handled = true;
            var palette = new CommandPalette(_vm) { Owner = this };
            palette.ShowDialog();
        }
    }
}