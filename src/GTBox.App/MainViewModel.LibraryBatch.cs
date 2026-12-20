using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows.Threading;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

/// <summary>
/// P0-3 游戏库多选批量后端（只新增 partial，不改 XAML / Models / AppSettings）：
/// 1) 选择仅作用于当前可见的 FilteredGames（选择对象是库内 live GameEntry，按 Id 去重）；
/// 2) 批量加/删标签、批量隐藏/取消隐藏、批量从游戏库移除：先快照，再一次 TrySaveLibrary；
///    保存失败时整体恢复内存并沿用 TrySaveLibrary 的 Ui.Error / Log.Error / StatusText 报错，不假成功；
/// 3) 批量移除只改 library.json 对应的内存集合与库条目，不调用任何文件/目录删除，不触碰 tags.json、
///    翻译项目、备份或游戏本体；后端不弹确认框（由 UI 在调用前 Ui.Confirm）。
/// </summary>
public sealed partial class MainViewModel
{
    private const string LibraryBatchSaveAddTag = "批量添加标签";
    private const string LibraryBatchSaveRemoveTag = "批量移除标签";
    private const string LibraryBatchSaveHide = "批量隐藏游戏";
    private const string LibraryBatchSaveUnhide = "批量取消隐藏游戏";
    private const string LibraryBatchSaveRemove = "批量从游戏库移除";

    private bool _libraryMultiSelectMode;
    private bool _librarySelectionWatcherAttached;
    private bool _librarySelectionPruneQueued;
    private bool _lastLibraryBatchFailed;

    private sealed class LibraryTagIdsChange
    {
        public GameEntry Game = null!;
        public bool HadList;
        public List<string>? OriginalIds;
    }

    // ───────────── 公开状态（只读，供 XAML 绑定） ─────────────

    /// <summary>
    /// 会话级多选模式，默认 false（不持久化）；退出模式会清空选择。
    /// 提供 setter 以便 XAML 直接 TwoWay 绑定（内部转发到 <see cref="SetLibraryMultiSelectMode"/>）。
    /// </summary>
    public bool LibraryMultiSelectMode
    {
        get => _libraryMultiSelectMode;
        set => SetLibraryMultiSelectMode(value);
    }

    /// <summary>当前选中的可见游戏数。</summary>
    public int SelectedLibraryCount => SelectedLibraryGames.Count;

    /// <summary>是否有选中的可见游戏（批量工具条可见性/可用性绑定）。</summary>
    public bool HasLibrarySelection => SelectedLibraryGames.Count > 0;

    /// <summary>当前选中的可见游戏（顺序＝点选顺序；全选时＝当前 FilteredGames 显示顺序）。请只通过方法修改，不要直接增删。</summary>
    public ObservableCollection<GameEntry> SelectedLibraryGames { get; } = new();

    /// <summary>最近一次批量操作是否保存失败（失败已回滚；供 UI 需要时绑定，普通情形读 StatusText / Ui.Error 即可）。</summary>
    public bool LastLibraryBatchFailed => _lastLibraryBatchFailed;

    // ───────────── 选择模型 ─────────────

    /// <summary>
    /// 进入/退出多选模式。默认 false；false 时清空全部选择并通知；true 不自动清空已有可见选择。
    /// </summary>
    public void SetLibraryMultiSelectMode(bool enabled)
    {
        EnsureLibrarySelectionWatcher();
        var modeChanged = _libraryMultiSelectMode != enabled;
        _libraryMultiSelectMode = enabled;
        if (modeChanged) OnPropertyChanged(nameof(LibraryMultiSelectMode));
        if (!enabled)
        {
            ClearLibrarySelection();
            return;
        }
        RefreshLibrarySelectionVisibility();
    }

    /// <summary>某个游戏当前是否被选中（按 Id 忽略大小写；null 返回 false）。</summary>
    public bool IsLibrarySelected(GameEntry? game)
    {
        if (game is null) return false;
        var id = game.Id ?? "";
        return SelectedLibraryGames.Any(g => ReferenceEquals(g, game) ||
                                             (id.Length > 0 && string.Equals(g.Id, id, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>
    /// 点选/取消一个当前可见的 FilteredGames 条目。不可见、已不在库中或 null 时安全返回 false（不新增选择）。
    /// 返回 true 表示操作后该游戏处于选中状态。
    /// </summary>
    public bool ToggleLibrarySelection(GameEntry? game)
    {
        EnsureLibrarySelectionWatcher();
        RefreshLibrarySelectionVisibility();
        if (game is null) return false;

        var id = game.Id ?? "";
        var alreadyIndex = FindSelectedIndex(game);
        if (alreadyIndex >= 0)
        {
            SelectedLibraryGames.RemoveAt(alreadyIndex);
            // 顺带清掉同 Id 的异常重复选择项（正常不会出现）。
            for (var i = SelectedLibraryGames.Count - 1; i >= 0; i--)
                if (IsSameGame(SelectedLibraryGames[i], game)) SelectedLibraryGames.RemoveAt(i);
            NotifyLibrarySelectionChanged();
            return false;
        }

        // 只接受当前 FilteredGames 中且仍是 Library.Games 成员（库内 live 对象）的条目。
        var visible = FilteredGames.FirstOrDefault(g => ReferenceEquals(g, game))
                      ?? FilteredGames.FirstOrDefault(g => id.Length > 0 && string.Equals(g.Id, id, StringComparison.OrdinalIgnoreCase));
        if (visible is null || !Library.Games.Contains(visible)) return false;

        SelectedLibraryGames.Add(visible);
        NotifyLibrarySelectionChanged();
        return true;
    }

    /// <summary>选中当前 FilteredGames 中全部可见条目（先清理不可见旧选择）。返回操作后的选中数量。</summary>
    public int SelectAllFilteredLibrary() => SelectAllVisibleLibrary(null);

    /// <summary>
    /// 供 Shell 接入自己的卡片级筛选（项目状态 chip / 标签 chip 只在 RefreshLibraryCards 过滤，不改 FilteredGames）：
    /// 只在 visibleGames 与 FilteredGames 的交集中全选；null 时等价于 <see cref="SelectAllFilteredLibrary"/>。
    /// </summary>
    public int SelectAllVisibleLibrary(IEnumerable<GameEntry>? visibleGames)
    {
        EnsureLibrarySelectionWatcher();
        HashSet<GameEntry>? allowed = visibleGames is null ? null : new HashSet<GameEntry>(visibleGames.Where(g => g is not null));
        RefreshLibrarySelectionVisibilityCore(allowed);
        foreach (var g in FilteredGames.ToList())
        {
            if (allowed is not null && !allowed.Contains(g)) continue;
            if (!Library.Games.Contains(g)) continue;
            if (FindSelectedIndex(g) >= 0) continue;
            SelectedLibraryGames.Add(g);
        }
        NotifyLibrarySelectionChanged();
        return SelectedLibraryGames.Count;
    }

    /// <summary>清空选择（不退出多选模式）。</summary>
    public void ClearLibrarySelection()
    {
        if (SelectedLibraryGames.Count == 0) return;
        SelectedLibraryGames.Clear();
        NotifyLibrarySelectionChanged();
    }

    /// <summary>
    /// 清理不存在、已隐藏/被筛选掉或不在当前 FilteredGames 中的选择；只保留仍可见的 live 条目。
    /// 过滤变化（搜索/收藏/隐藏/排序/刷新）后重建 FilteredGames 时由 MainViewModel.cs 的 1 行钩子调用；
    /// Shell 也可在 RefreshLibraryCards 后传入实际展示的游戏集合，覆盖卡片级 chip 筛选。
    /// </summary>
    public void RefreshLibrarySelectionVisibility(IEnumerable<GameEntry>? visibleGames = null)
    {
        if (SelectedLibraryGames.Count == 0)
        {
            _librarySelectionPruneQueued = false;
            return;
        }
        EnsureLibrarySelectionWatcher();
        HashSet<GameEntry>? allowed = visibleGames is null ? null : new HashSet<GameEntry>(visibleGames.Where(g => g is not null));
        RefreshLibrarySelectionVisibilityCore(allowed);
        _librarySelectionPruneQueued = false;
    }

    private void RefreshLibrarySelectionVisibilityCore(HashSet<GameEntry>? allowed)
    {
        var removed = 0;
        for (var i = SelectedLibraryGames.Count - 1; i >= 0; i--)
        {
            var g = SelectedLibraryGames[i];
            var visible = g is not null && FilteredGames.Contains(g) && Library.Games.Contains(g) &&
                          (allowed is null || allowed.Contains(g));
            if (visible) continue;
            SelectedLibraryGames.RemoveAt(i);
            removed++;
        }
        if (removed > 0) NotifyLibrarySelectionChanged();
    }

    private void NotifyLibrarySelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedLibraryCount));
        OnPropertyChanged(nameof(HasLibrarySelection));
    }

    private void SetLastLibraryBatchFailed(bool failed)
    {
        if (_lastLibraryBatchFailed == failed) return;
        _lastLibraryBatchFailed = failed;
        OnPropertyChanged(nameof(LastLibraryBatchFailed));
    }

    private static bool IsSameGame(GameEntry? a, GameEntry? b)
    {
        if (a is null || b is null) return false;
        if (ReferenceEquals(a, b)) return true;
        var id = a.Id ?? "";
        return id.Length > 0 && string.Equals(id, b.Id, StringComparison.OrdinalIgnoreCase);
    }

    private int FindSelectedIndex(GameEntry game)
    {
        for (var i = 0; i < SelectedLibraryGames.Count; i++)
            if (IsSameGame(SelectedLibraryGames[i], game)) return i;
        return -1;
    }

    private void EnsureLibrarySelectionWatcher()
    {
        if (_librarySelectionWatcherAttached) return;
        _librarySelectionWatcherAttached = true;
        FilteredGames.CollectionChanged += OnFilteredGamesChangedForLibrarySelection;
    }

    private void OnFilteredGamesChangedForLibrarySelection(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (SelectedLibraryGames.Count == 0) return;
        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                // RebuildFilteredGames 是 Clear（Reset）+ 多次 Add；Add 阶段不能把“尚未轮到的旧选择”误删。
                return;
            case NotifyCollectionChangedAction.Reset:
                // Rebuild 结束由 RebuildFilteredGames 末尾钩子同步清理；若是外部直接 Clear/Reset，则投递一次收尾清理。
                QueueLibrarySelectionPruneAfterReset();
                return;
            default:
                // Remove / Replace / Move：FilteredGames 已更新，直接按当前可见集合清理。
                RefreshLibrarySelectionVisibilityCore(null);
                return;
        }
    }

    private void QueueLibrarySelectionPruneAfterReset()
    {
        if (_librarySelectionPruneQueued) return;
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished) return;
        _librarySelectionPruneQueued = true;
        try
        {
            dispatcher.BeginInvoke(new Action(() =>
            {
                _librarySelectionPruneQueued = false;
                RefreshLibrarySelectionVisibility();
            }), DispatcherPriority.Background);
        }
        catch
        {
            _librarySelectionPruneQueued = false;
        }
    }

    // ───────────── 批量标签 ─────────────

    /// <summary>
    /// 批量为选中游戏添加一个库标签（实际模型：GTBox.Core.Models.LibraryTag，非 GameTag）。
    /// 保持各游戏原有 TagIds 顺序，仅在末尾追加；已有该标签（忽略大小写）的游戏跳过；已存在重复引用不主动重写。
    /// 有实际改动时只调用一次 TrySaveLibrary("批量添加标签")。返回实际改动并在成功后持久化的游戏数；
    /// 无选择/空标签/全部已带该标签/保存失败返回 0（失败时 LastLibraryBatchFailed=true，内存整体回滚）。
    /// 后端不校验/不修改 tags.json 定义，调用方应传入来自 LibraryTagStore.Tags 的标签。
    /// </summary>
    public int BatchAddTagToSelected(LibraryTag? tag)
    {
        EnsureLibrarySelectionWatcher();
        SetLastLibraryBatchFailed(false);
        RefreshLibrarySelectionVisibility();
        var tagId = tag?.Id ?? "";
        if (tag is null || string.IsNullOrWhiteSpace(tagId)) return 0;
        var selectedCount = SelectedLibraryGames.Count;
        if (selectedCount == 0) return 0;

        var tagName = string.IsNullOrWhiteSpace(tag.Name) ? tagId : tag.Name;
        var originalLibraryOrder = Library.Games.ToList();
        var changes = new List<LibraryTagIdsChange>();
        foreach (var g in SelectedLibraryGames.ToList())
        {
            if (g is null) continue;
            var live = ResolveLiveLibraryGame(g);
            if (live is null || changes.Any(c => ReferenceEquals(c.Game, live))) continue;
            var hadList = live.TagIds is not null;
            var ids = live.TagIds;
            if (ids is not null && ids.Any(id => string.Equals(id, tagId, StringComparison.OrdinalIgnoreCase))) continue;
            changes.Add(new LibraryTagIdsChange
            {
                Game = live,
                HadList = hadList,
                OriginalIds = ids?.ToList()
            });
        }

        if (changes.Count == 0)
        {
            StatusText = $"选中的 {selectedCount} 个游戏均已带有标签「{tagName}」，未做更改";
            return 0;
        }

        foreach (var c in changes)
        {
            var ids = c.Game.TagIds;
            if (ids is null)
            {
                ids = new List<string>();
                c.Game.TagIds = ids;
            }
            ids.Add(tagId);
        }

        var saved = false;
        try
        {
            saved = TrySaveLibrary(LibraryBatchSaveAddTag);
        }
        catch (Exception ex)
        {
            RollbackLibraryTagIds(changes, originalLibraryOrder);
            ReportStorageError(LibraryBatchSaveAddTag, ex);
            SetLastLibraryBatchFailed(true);
            StatusText = $"批量添加标签失败，已恢复选中的 {changes.Count} 个游戏的原有标签（原游戏库未被覆盖）";
            return 0;
        }
        if (!saved)
        {
            RollbackLibraryTagIds(changes, originalLibraryOrder);
            SetLastLibraryBatchFailed(true);
            StatusText = $"批量添加标签失败，已恢复选中的 {changes.Count} 个游戏的原有标签（原游戏库未被覆盖）";
            return 0;
        }

        // 重建可见集合只为了触发既有 Shell 的 FilteredGames.CollectionChanged 刷新卡片/标签徽标；可见集合与选择保持不变。
        RebuildFilteredGames();
        StatusText = $"已为 {changes.Count} 个游戏添加标签「{tagName}」";
        return changes.Count;
    }

    /// <summary>
    /// 批量从选中游戏移除一个库标签：移除该标签的所有匹配引用（忽略大小写，语义同现有标签勾选/协调器），
    /// 其他 TagIds 的顺序、重复与大小写保持原样。有实际改动时只保存一次。
    /// 返回实际改动并在成功后持久化的游戏数；无选择/空标签/均未带该标签/保存失败返回 0（失败整体回滚）。
    /// 只改 library.json 中的引用，不改 tags.json 的标签定义。
    /// </summary>
    public int BatchRemoveTagFromSelected(LibraryTag? tag)
    {
        EnsureLibrarySelectionWatcher();
        SetLastLibraryBatchFailed(false);
        RefreshLibrarySelectionVisibility();
        var tagId = tag?.Id ?? "";
        if (tag is null || string.IsNullOrWhiteSpace(tagId)) return 0;
        var selectedCount = SelectedLibraryGames.Count;
        if (selectedCount == 0) return 0;

        var tagName = string.IsNullOrWhiteSpace(tag.Name) ? tagId : tag.Name;
        var originalLibraryOrder = Library.Games.ToList();
        var changes = new List<LibraryTagIdsChange>();
        foreach (var g in SelectedLibraryGames.ToList())
        {
            if (g is null) continue;
            var live = ResolveLiveLibraryGame(g);
            if (live is null || changes.Any(c => ReferenceEquals(c.Game, live))) continue;
            if (live.TagIds is not { } ids) continue;
            if (!ids.Any(id => string.Equals(id, tagId, StringComparison.OrdinalIgnoreCase))) continue;
            changes.Add(new LibraryTagIdsChange
            {
                Game = live,
                HadList = true,
                OriginalIds = ids.ToList()
            });
        }

        if (changes.Count == 0)
        {
            StatusText = $"选中的 {selectedCount} 个游戏均未带有标签「{tagName}」，未做更改";
            return 0;
        }

        foreach (var c in changes)
        {
            c.Game.TagIds?.RemoveAll(id => string.Equals(id, tagId, StringComparison.OrdinalIgnoreCase));
        }

        var saved = false;
        try
        {
            saved = TrySaveLibrary(LibraryBatchSaveRemoveTag);
        }
        catch (Exception ex)
        {
            RollbackLibraryTagIds(changes, originalLibraryOrder);
            ReportStorageError(LibraryBatchSaveRemoveTag, ex);
            SetLastLibraryBatchFailed(true);
            StatusText = $"批量移除标签失败，已恢复选中的 {changes.Count} 个游戏的原有标签（原游戏库未被覆盖）";
            return 0;
        }
        if (!saved)
        {
            RollbackLibraryTagIds(changes, originalLibraryOrder);
            SetLastLibraryBatchFailed(true);
            StatusText = $"批量移除标签失败，已恢复选中的 {changes.Count} 个游戏的原有标签（原游戏库未被覆盖）";
            return 0;
        }

        RebuildFilteredGames();
        StatusText = $"已从 {changes.Count} 个游戏移除标签「{tagName}」";
        return changes.Count;
    }

    private static void RollbackLibraryTagIds(List<LibraryTagIdsChange> changes, List<GameEntry> originalLibraryOrder)
    {
        foreach (var c in changes)
        {
            if (!c.HadList)
            {
                c.Game.TagIds = null!;
                continue;
            }
            var original = c.OriginalIds ?? new List<string>();
            if (c.Game.TagIds is { } current)
            {
                current.Clear();
                current.AddRange(original);
            }
            else
            {
                c.Game.TagIds = new List<string>(original);
            }
        }
    }

    private GameEntry? ResolveLiveLibraryGame(GameEntry selected)
    {
        var live = Library.Games.FirstOrDefault(g => ReferenceEquals(g, selected));
        if (live is not null) return live;
        var id = selected.Id ?? "";
        if (id.Length == 0) return null;
        return Library.Games.FirstOrDefault(g => string.Equals(g.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    // ───────────── 批量隐藏 / 取消隐藏 ─────────────

    /// <summary>
    /// 批量设置选中游戏的 Hidden 状态。只改 GameEntry.Hidden，一次保存；不删除条目/文件/项目/备份。
    /// 已是目标状态的选中项跳过；成功返回实际改动数（失败返回 0 并整体回滚、LastLibraryBatchFailed=true）。
    /// 成功后重建 FilteredGames 并通知 HiddenCount / LibraryEmptyHint：
    /// · LibraryShowHidden=false 时新隐藏的游戏会离开 FilteredGames，选择钩子自动把不可见项移出选择；
    /// · LibraryShowHidden=true 时隐藏/取消隐藏后仍可见，选择保留，便于继续批量取消隐藏；
    /// · 取消隐藏不会从 FilteredGames 移除任何项，原可见选择保留。
    /// </summary>
    public int BatchSetHiddenForSelected(bool hidden)
    {
        EnsureLibrarySelectionWatcher();
        SetLastLibraryBatchFailed(false);
        RefreshLibrarySelectionVisibility();
        if (SelectedLibraryGames.Count == 0) return 0;

        var originalLibraryOrder = Library.Games.ToList();
        var changes = new List<(GameEntry Game, bool OldHidden)>();
        foreach (var g in SelectedLibraryGames.ToList())
        {
            if (g is null) continue;
            var live = ResolveLiveLibraryGame(g);
            if (live is null || changes.Any(c => ReferenceEquals(c.Game, live))) continue;
            if (live.Hidden == hidden) continue;
            changes.Add((live, live.Hidden));
        }

        if (changes.Count == 0)
        {
            StatusText = hidden ? "选中的游戏均已处于隐藏状态，未做更改" : "选中的游戏均未隐藏，未做更改";
            return 0;
        }

        foreach (var c in changes) c.Game.Hidden = hidden;
        var action = hidden ? LibraryBatchSaveHide : LibraryBatchSaveUnhide;
        var saved = false;
        try
        {
            saved = TrySaveLibrary(action);
        }
        catch (Exception ex)
        {
            RollbackHidden(changes, originalLibraryOrder);
            ReportStorageError(action, ex);
            SetLastLibraryBatchFailed(true);
            OnPropertyChanged(nameof(HiddenCount));
            StatusText = hidden
                ? $"批量隐藏游戏失败，已恢复选中的 {changes.Count} 个游戏为未隐藏（原游戏库未被覆盖）"
                : $"批量取消隐藏游戏失败，已恢复选中的 {changes.Count} 个游戏为已隐藏（原游戏库未被覆盖）";
            return 0;
        }
        if (!saved)
        {
            RollbackHidden(changes, originalLibraryOrder);
            SetLastLibraryBatchFailed(true);
            OnPropertyChanged(nameof(HiddenCount));
            StatusText = hidden
                ? $"批量隐藏游戏失败，已恢复选中的 {changes.Count} 个游戏为未隐藏（原游戏库未被覆盖）"
                : $"批量取消隐藏游戏失败，已恢复选中的 {changes.Count} 个游戏为已隐藏（原游戏库未被覆盖）";
            return 0;
        }

        RebuildFilteredGames(); // 末尾钩子按新的可见集合清理选择
        OnPropertyChanged(nameof(HiddenCount));
        OnPropertyChanged(nameof(LibraryEmptyHint));
        StatusText = hidden
            ? $"已隐藏选中的 {changes.Count} 个游戏" + (LibraryShowHidden ? "" : "，可在「显示已隐藏」中查看")
            : $"已取消隐藏选中的 {changes.Count} 个游戏";
        return changes.Count;
    }

    private static void RollbackHidden(List<(GameEntry Game, bool OldHidden)> changes, List<GameEntry> originalLibraryOrder)
    {
        foreach (var c in changes) c.Game.Hidden = c.OldHidden;
    }

    // ───────────── 批量从游戏库移除 ─────────────

    /// <summary>
    /// 把选中的游戏条目从游戏库移除：只从 Library.Games 删除对应条目、同步移除 VM 的 Games/FilteredGames 条目并清空选择，
    /// 一次 TrySaveLibrary("批量从游戏库移除")。不调用任何文件/目录删除，不删除游戏本体/文件夹，不删除翻译项目或备份，
    /// 不修改 tags.json 定义；被移除条目上的 TagIds 随条目一起不再属于库（标签定义保留）。
    /// 后端不弹确认框：UI 必须先展示确认（建议含数量与“只移除库内记录，不删除游戏/项目/备份”），用户确认后再调用。
    /// 成功返回移除的库条目数；空选择返回 0；保存失败整体恢复 Library.Games / Games 原顺序与引用，返回 0。
    /// </summary>
    public int BatchRemoveSelectedFromLibrary()
    {
        EnsureLibrarySelectionWatcher();
        SetLastLibraryBatchFailed(false);
        RefreshLibrarySelectionVisibility();
        if (SelectedLibraryGames.Count == 0) return 0;

        var originalLibraryOrder = Library.Games.ToList();
        var originalGamesOrder = Games.ToList();
        var targets = new List<GameEntry>();
        var targetIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in SelectedLibraryGames.ToList())
        {
            if (g is null) continue;
            var live = ResolveLiveLibraryGame(g);
            if (live is null) continue;
            var id = live.Id ?? "";
            if (targets.Any(t => ReferenceEquals(t, live))) continue;
            targets.Add(live);
            if (id.Length > 0) targetIds.Add(id);
        }
        if (targets.Count == 0)
        {
            StatusText = "选中的游戏已不在游戏库中，未做更改";
            return 0;
        }

        // 只做库内集合变更：不调用任何文件/目录删除接口，也不触碰项目/备份/游戏目录。
        Library.Games.RemoveAll(g => targetIds.Contains(g.Id ?? ""));
        var saved = false;
        try
        {
            saved = TrySaveLibrary(LibraryBatchSaveRemove);
        }
        catch (Exception ex)
        {
            RollbackLibraryMembership(originalLibraryOrder, originalGamesOrder);
            ReportStorageError(LibraryBatchSaveRemove, ex);
            SetLastLibraryBatchFailed(true);
            StatusText = $"批量从游戏库移除失败，已恢复选中的 {targets.Count} 个库条目（原游戏库未被覆盖；游戏文件、翻译项目与备份未改动）";
            return 0;
        }
        if (!saved)
        {
            RollbackLibraryMembership(originalLibraryOrder, originalGamesOrder);
            SetLastLibraryBatchFailed(true);
            StatusText = $"批量从游戏库移除失败，已恢复选中的 {targets.Count} 个库条目（原游戏库未被覆盖；游戏文件、翻译项目与备份未改动）";
            return 0;
        }

        // 保存成功后才动 UI 集合同步对象：若被移除条目是当前选中游戏，按现有 RemoveGame 语义清空 SelectedGame。
        var current = SelectedGame;
        if (current is not null && targetIds.Contains(current.Id ?? "")) SelectedGame = null;
        for (var i = Games.Count - 1; i >= 0; i--)
        {
            if (targetIds.Contains(Games[i].Id ?? "")) Games.RemoveAt(i);
        }
        ClearLibrarySelection();
        RebuildFilteredGames();
        OnPropertyChanged(nameof(GameCountText));
        OnPropertyChanged(nameof(FavoriteCount));
        OnPropertyChanged(nameof(HiddenCount));
        NotifyLibraryChanged();
        StatusText = $"已从游戏库移除选中的 {targets.Count} 个游戏（只移除库内记录；游戏文件、翻译项目与备份均保留）";
        return targets.Count;
    }

    private void RollbackLibraryMembership(List<GameEntry> originalLibraryOrder, List<GameEntry> originalGamesOrder)
    {
        // TrySave 在写入失败前可能已替换 LibraryStore.Games 列表，故恢复必须作用于当前列表（清空后按原顺序放回原对象引用）。
        var live = Library.Games;
        live.Clear();
        live.AddRange(originalLibraryOrder);
        if (!Games.SequenceEqual(originalGamesOrder, ReferenceEqualityComparer.Instance))
        {
            Games.Clear();
            foreach (var g in originalGamesOrder) Games.Add(g);
        }
    }
}
